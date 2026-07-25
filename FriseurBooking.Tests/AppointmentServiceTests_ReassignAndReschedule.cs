using System.Data;
using System.Data.Common;
using FluentAssertions;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;
using Moq.Protected;

namespace FriseurBooking.Tests;

// Test luồng kéo-thả backend: gán thợ + tịnh tiến ca trong Serializable Transaction,
// re-validate slot, chống self-collision, và ánh xạ lỗi concurrency.
public class AppointmentServiceTests_ReassignAndReschedule
{
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;
    private readonly IAppointmentService _sut;

    // Thợ ĐÍCH ổn định của cột kéo-thả: đủ năng lực cắt + hóa chất -> nhận mọi dịch vụ mẫu.
    // Per-staff model: TargetStaffId truyền vào ValidateSlot phải CÓ trong roster & hợp vai, nếu không -> StaffNotCapable.
    private static readonly Guid TargetStaffId = Guid.NewGuid();

    // Dịch vụ nhẹ mẫu: Cắt 30p, không chờ, sấy 15p, buffer 0, 3 slot song song
    private static readonly ServiceTimeConfig LightService =
        new(30, 0, 15, 0, 3, false, true, "35");

    public AppointmentServiceTests_ReassignAndReschedule()
    {
        _appointmentRepoMock = new Mock<IAppointmentRepository>();
        _hairServiceRepoMock = new Mock<IHairServiceRepository>();
        _staffRepoMock = new Mock<IStaffRepository>();
        _customerRepoMock = new Mock<ICustomerRepository>();
        _connectionFactoryMock = new Mock<IDbConnectionFactory>();
        _dateTimeMock = new Mock<IDateTimeProvider>();

        _dateTimeMock.Setup(x => x.BerlinTimeZone)
            .Returns(TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

        // Roster mặc định: 1 thợ đích đủ năng lực (cắt + hóa chất) -> Engine per-staff dựng đúng cột.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = TargetStaffId, Name = "Hung", Title = "Meister", IsCutting = true, IsChemical = true },
            }));

        // Mặc định: khách KHÔNG trùng lịch (Ticket 03B) -> mọi test reassign cũ vẫn xanh.
        _appointmentRepoMock
            .Setup(x => x.HasCustomerOverlapAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<Guid?>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));

        _sut = new AppointmentService(
            _appointmentRepoMock.Object,
            _hairServiceRepoMock.Object,
            _staffRepoMock.Object,
            _customerRepoMock.Object,
            _connectionFactoryMock.Object,
            _dateTimeMock.Object);
    }

    private Mock<DbTransaction> SetupDbTransactionMock()
    {
        var dbTransactionMock = new Mock<DbTransaction>();
        var dbConnectionMock = new Mock<DbConnection>();

        dbConnectionMock.Protected()
            .Setup<ValueTask<DbTransaction>>("BeginDbTransactionAsync",
                ItExpr.IsAny<IsolationLevel>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(dbTransactionMock.Object);

        _connectionFactoryMock.Setup(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(dbConnectionMock.Object);

        return dbTransactionMock;
    }

    // Ca đang kéo (Confirmed, đang ở Sảnh chờ StaffId=Guid.Empty), sẽ bị tịnh tiến sang giờ mới
    private static Appointment BuildDraggedAppointment(Guid id, Guid serviceId, Guid? customerId = null)
    {
        var start = new DateTime(2026, 7, 20, 6, 0, 0, DateTimeKind.Utc);
        return Appointment.Restore(
            id: id, customerId: customerId ?? Guid.NewGuid(), serviceId: serviceId, staffId: Guid.Empty,
            token: "tok", startTime: start, serviceEnd: start.AddMinutes(30),
            waitingEnd: start.AddMinutes(30), endTime: start.AddMinutes(45),
            priceAtBooking: "35", status: "Confirmed", isWalkIn: false, notesFromCustomer: null,
            createdAt: new DateTime(2026, 7, 1, 8, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Reassign_HappyPath_GanThoTinhTienGio_LoaiChinhCaKhoiTimeline_RoiCommit()
    {
        // Arrange
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var newStartTime = new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2)); // 11:00 Berlin = 09:00 UTC

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId)));

        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));

        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));

        // Giờ Berlin hiện tại 09:30 -> cutoff block 1; ca thả block 4 (11:00) > cutoff nên hợp lệ
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 9, 30, 0, DateTimeKind.Utc));

        _appointmentRepoMock.Setup(x => x.UpdateAppointmentAsync(
                It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();

        // Ca được khóa dòng: GetById phải chạy với transaction != null (FOR UPDATE)
        _appointmentRepoMock.Verify(x => x.GetByIdAsync(
            appointmentId, It.IsNotNull<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);

        // Self-collision: timeline phải loại chính ca đang kéo (excludeId == appointmentId)
        _appointmentRepoMock.Verify(x => x.GetExistingAppointmentsAsync(
            It.IsAny<DateOnly>(), appointmentId, It.IsAny<CancellationToken>()), Times.Once);

        // Update ghi đúng thợ mới + giờ đã tịnh tiến (11:00 Berlin = 09:00 UTC), độ dài pha bảo toàn
        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.Is<Appointment>(a =>
                a.StaffId == staffId &&
                a.StartTime == new DateTime(2026, 7, 20, 9, 0, 0, DateTimeKind.Utc) &&
                a.ServiceEnd == new DateTime(2026, 7, 20, 9, 30, 0, DateTimeKind.Utc) &&
                a.EndTime == new DateTime(2026, 7, 20, 9, 45, 0, DateTimeKind.Utc)),
            It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);

        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_Admin_LapKhoangChet30p_VuotLuat7_VanGhiThanhCong()
    {
        // Ticket 03A: Anh Chủ kéo ca vào ô để lại đúng 1 lỗ 30' chết kẹp cạnh ca bận (10001...).
        // Khách online sẽ bị Luật 7 chặn — nhưng bối cảnh AdminOverride THẢ LỎNG -> phải ghi thành công.
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var newStartTime = new DateTimeOffset(2026, 7, 20, 10, 0, 0, TimeSpan.FromHours(2)); // 10:00 Berlin = block 2

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId)));
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));

        // 1 ca bận chiếm block 0 (09:00–09:30) -> thả vào block 2 để lại block 1 là lỗ chết
        var busyBlockZero = new AppointmentTimeData(
            StartTime: new DateTime(2026, 7, 20, 9, 0, 0),
            ServiceEnd: new DateTime(2026, 7, 20, 9, 30, 0),
            WaitingEnd: new DateTime(2026, 7, 20, 9, 30, 0),
            EndTime: new DateTime(2026, 7, 20, 9, 30, 0),
            IsChemical: false, IsCutting: false,
            // Ca generic chiếm block 0 trên cột thợ đích -> để lại block 1 là lỗ chết cạnh ca thả (block 2).
            StaffId: TargetStaffId);
        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData> { busyBlockZero }.AsReadOnly()));

        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc));

        _appointmentRepoMock.Setup(x => x.UpdateAppointmentAsync(
                It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert: Admin được lấp gap -> ghi + commit
        result.IsSuccess.Should().BeTrue();
        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reassign_KeoVeQuaKhu_ThiChanSlotInPast_KhongGhiKhongCommit()
    {
        // Arrange: giờ hiện tại 15:00 nhưng thả ca về 09:00 -> block quá khứ (Lead Time Lễ tân chặn lùi)
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var newStartTime = new DateTimeOffset(2026, 7, 20, 9, 0, 0, TimeSpan.FromHours(2)); // 09:00 Berlin

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId)));
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));
        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 15, 0, 0, DateTimeKind.Utc));

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        // Admin kéo lùi quá khứ -> lý do CỤ THỂ (không còn TimeSlotOccupied chung chung)
        result.ErrorInfo.Should().Be(AppointmentErrors.SlotInPast);

        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_KhiCaKhongTonTai_ThiTraNotFound_KhongGhi()
    {
        var appointmentId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var newStartTime = new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2));

        SetupDbTransactionMock();
        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Failure(AppointmentErrors.NotFound));

        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.NotFound);
        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_KhiStaffIdRong_ThiChanTruocKhiMoTransaction()
    {
        var result = await _sut.ReassignAndRescheduleAsync(
            Guid.NewGuid(), Guid.Empty,
            new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2)), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(StaffErrors.InvalidStaffId);

        // Guard chặn sớm: không mở connection, không đụng DB
        _connectionFactoryMock.Verify(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _appointmentRepoMock.Verify(x => x.GetByIdAsync(
            It.IsAny<Guid>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_KhiAppointmentIdRong_ThiTraNotFound()
    {
        var result = await _sut.ReassignAndRescheduleAsync(
            Guid.Empty, Guid.NewGuid(),
            new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2)), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.NotFound);
        _connectionFactoryMock.Verify(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_GayTrungLichCungKhach_ThiChanCustomerDoubleBooked_KhongGhi()
    {
        // Ticket 03B: slot hợp lệ (Admin) nhưng khách đã có ca khác chồng giờ ở cột thợ khác
        // -> Hard Constraint CustomerDoubleBooked chặn, KHÔNG update, KHÔNG commit.
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var customerId = Guid.NewGuid();
        var newStartTime = new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2));

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId, customerId)));
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));
        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 9, 30, 0, DateTimeKind.Utc));

        // Khách này đã có ca chồng giờ -> repo báo overlap = true (loại chính ca đang kéo)
        _appointmentRepoMock.Setup(x => x.HasCustomerOverlapAsync(
                customerId, It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.CustomerDoubleBooked);

        // Overlap check phải loại CHÍNH ca đang kéo (excludeAppointmentId == appointmentId)
        _appointmentRepoMock.Verify(x => x.HasCustomerOverlapAsync(
            customerId, It.IsAny<DateTime>(), It.IsAny<DateTime>(),
            appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);

        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reassign_ChongGioNhungKhacKhach_ThiVanGhiThanhCong()
    {
        // Ticket 03B: chồng giờ với ca của KHÁCH KHÁC không phải lỗi -> repo overlap=false -> ghi bình thường.
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var customerId = Guid.NewGuid();
        var newStartTime = new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2));

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId, customerId)));
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));
        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 9, 30, 0, DateTimeKind.Utc));
        _appointmentRepoMock.Setup(x => x.UpdateAppointmentAsync(
                It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        // Overlap = false (mặc định constructor) -> khác khách, không đụng nhau

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _appointmentRepoMock.Verify(x => x.HasCustomerOverlapAsync(
            customerId, It.IsAny<DateTime>(), It.IsAny<DateTime>(),
            appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        _appointmentRepoMock.Verify(x => x.UpdateAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reassign_KhiUpdateDinhConcurrency_ThiTraLoi_VaRollback()
    {
        // Arrange: mọi thứ hợp lệ nhưng Update va chạm Serializable (40001) -> repo trả ConcurrentCollision
        var appointmentId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var staffId = TargetStaffId;
        var newStartTime = new DateTimeOffset(2026, 7, 20, 11, 0, 0, TimeSpan.FromHours(2));

        var transactionMock = SetupDbTransactionMock();

        _appointmentRepoMock.Setup(x => x.GetByIdAsync(appointmentId, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Appointment>.Success(BuildDraggedAppointment(appointmentId, serviceId)));
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(LightService));
        _appointmentRepoMock.Setup(x => x.GetExistingAppointmentsAsync(
                It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 20, 9, 30, 0, DateTimeKind.Utc));

        _appointmentRepoMock.Setup(x => x.UpdateAppointmentAsync(
                It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(AppointmentErrors.ConcurrentCollision));

        // Act
        var result = await _sut.ReassignAndRescheduleAsync(appointmentId, staffId, newStartTime, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.ConcurrentCollision);
        transactionMock.Verify(x => x.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}