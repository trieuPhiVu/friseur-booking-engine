using System.Data;
using System.Data.Common;
using FluentValidation;
using FluentValidation.Results;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;
using Moq.Protected;

namespace FriseurBooking.Tests;

public class HairBookingServiceTests_CreateAppointment
{
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<IValidator<GetAvailableSlotsRequest>> _getSlotsValidatorMock;
    private readonly Mock<IValidator<CreateBookingRequest>> _createBookingValidatorMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;

    // Mô hình per-staff: roster 2 thợ chuyên vai. Ca hóa chất cũ dồn lên Chemist, ca cắt mới
    // được AUTO-GÁN sang Cutter đang rảnh -> thay cho UnassignedStaffId (Warteliste ảo) của model cũ.
    private static readonly Guid CutterId = Guid.NewGuid();
    private static readonly Guid ChemistId = Guid.NewGuid();

    private readonly IBookingService _hairBookingService;

    public HairBookingServiceTests_CreateAppointment()
    {
        _connectionFactoryMock = new Mock<IDbConnectionFactory>();
        _hairServiceRepoMock = new Mock<IHairServiceRepository>();
        _customerRepoMock = new Mock<ICustomerRepository>();
        _appointmentRepoMock = new Mock<IAppointmentRepository>();
        _staffRepoMock = new Mock<IStaffRepository>();
        _getSlotsValidatorMock = new Mock<IValidator<GetAvailableSlotsRequest>>();
        _createBookingValidatorMock = new Mock<IValidator<CreateBookingRequest>>();
        _dateTimeMock = new Mock<IDateTimeProvider>();

        // 🟢 Cấu hình mặc định cho FluentValidation để luôn IsValid = true (Happy Path)
        _getSlotsValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<GetAvailableSlotsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FluentValidation.Results.ValidationResult());

        _createBookingValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<CreateBookingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FluentValidation.Results.ValidationResult());

        // Roster mặc định: 1 thợ cắt + 1 thợ hóa chất -> Engine per-staff auto-gán đúng vai.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = CutterId, Name = "Hung", Title = "Meister", IsCutting = true },
                new() { Id = ChemistId, Name = "Mai", Title = "Farbspezialistin", IsChemical = true },
            }));

        // Mặc định: khách KHÔNG tự trùng lịch (Ticket 03B) -> mọi happy-path cũ vẫn xanh.
        _appointmentRepoMock
            .Setup(x => x.HasCustomerOverlapAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<Guid?>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));

        _hairBookingService = new BookingService(
            _connectionFactoryMock.Object,
            _hairServiceRepoMock.Object,
            _customerRepoMock.Object,
            _appointmentRepoMock.Object,
            _staffRepoMock.Object,
            _getSlotsValidatorMock.Object,
            _createBookingValidatorMock.Object,
            _dateTimeMock.Object
        );
    }

    private (Mock<DbConnection> ConnectionMock, Mock<DbTransaction> TransactionMock) SetupDbTransactionMock()
    {
        var dbTransactionMock = new Mock<DbTransaction>();
        var dbConnectionMock = new Mock<DbConnection>();

        // Setup cho hàm BeginTransactionAsync trả về cái transaction giả
        dbConnectionMock.Protected()
            .Setup<ValueTask<DbTransaction>>("BeginDbTransactionAsync",
                ItExpr.IsAny<IsolationLevel>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(dbTransactionMock.Object);

        // Setup cho Factory trả về cái connection giả
        _connectionFactoryMock.Setup(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(dbConnectionMock.Object);

        return (dbConnectionMock, dbTransactionMock);
    }

    [Fact]
    public async Task CreateBookingAsync_WhenSalonPoolIsEmpty_ShouldAssignVirtualStaffAndReturnSuccessGuid()
    {
        // Arrange
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(2026, 7, 15, 14, 30, 0, TimeSpan.FromHours(2)),
            FullName = "Bân Triệu",
            Phone = "017685992706",
            Email = "ban.trieu@domain.de",
            Notes = "Kein Haarspray"
        };

        var (connectionMock, transactionMock) = SetupDbTransactionMock();
        // 1. Validator trả về hợp lệ
        _createBookingValidatorMock.Setup(x => x.ValidateAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        // 2. Cấu hình dịch vụ (Cắt tóc 30p, không chờ, 15p sấy, 15p dọn dẹp)
        var config = new ServiceTimeConfig(30, 0, 15, 15, 15, false, true, "35");
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(config));

        // 3. Tiệm vắng không có lịch hẹn nào
        _appointmentRepoMock.Setup(x =>
                x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));

        // 4. Giả lập giờ Berlin hiện tại (Để tính Lead Time)
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 15, 10, 0, 0, DateTimeKind.Utc));

        // 5. Upsert Customer ra ID mới ngon lành
        var customerId = Guid.NewGuid();
        _customerRepoMock.Setup(x => x.UpsertCustomerAsync(
                It.IsAny<Customer>(),
                It.IsAny<DbTransaction>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(customerId));

        // 6. Insert Appointment thành công
        var expectedAppointmentId = Guid.NewGuid();
        _appointmentRepoMock.Setup(x => x.InsertAppointmentAsync(
                It.IsAny<Appointment>(),
                It.IsAny<DbTransaction>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(expectedAppointmentId));

        // Act
        var result = await _hairBookingService.CreateBookingAsync(request, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        // [BÙNG PHÁT CHẶT CHẼ NẰM Ở ĐÂY]
        // Per-staff: ca cắt được AUTO-GÁN sang thợ cắt đang rảnh (không còn Warteliste ảo).
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a => a.CustomerId == customerId && a.StaffId == CutterId),
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);

        _customerRepoMock.Verify(x => x.UpsertCustomerAsync(
            It.Is<Customer>(c =>
                c.FullName == "Bân Triệu" && c.Phone == "+4917685992706"), // Đã qua PhoneHelper chuẩn hóa
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // Ca cắt phải rơi vào đúng thợ cắt hợp vai (CutterId), không bao giờ Guid.Empty
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a => a.CustomerId == customerId && a.StaffId == CutterId && a.StaffId != Guid.Empty),
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // Kiểm tra xem Transaction có được Commit thành công không
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // Ticket 03B: khách quay lại (upsert khớp SĐT) đã có ca chồng giờ -> chặn CustomerDoubleBooked, KHÔNG insert.
    [Fact]
    public async Task CreateBooking_KhachTuTrungLichChongGio_ThiChanCustomerDoubleBooked_KhongInsert()
    {
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(2026, 7, 25, 14, 30, 0, TimeSpan.FromHours(2)),
            FullName = "Bân Triệu",
            Phone = "017685992706",
            Email = "ban.trieu@domain.de",
            Notes = null
        };

        var (_, transactionMock) = SetupDbTransactionMock();

        var config = new ServiceTimeConfig(30, 0, 15, 0, 3, false, true, "35");
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(config));
        _appointmentRepoMock.Setup(x =>
                x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        // Đặt CÙNG NGÀY (daysUntil=0) để không dính Luật 8 (ca nhỏ đặt xa) -> chạm được tới overlap check.
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 25, 10, 0, 0, DateTimeKind.Utc));

        var customerId = Guid.NewGuid();
        _customerRepoMock.Setup(x => x.UpsertCustomerAsync(
                It.IsAny<Customer>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(customerId));

        // Khách này đã có ca chồng giờ trong salon -> repo báo overlap = true
        _appointmentRepoMock.Setup(x => x.HasCustomerOverlapAsync(
                customerId, It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                null, It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        // Act
        var result = await _hairBookingService.CreateBookingAsync(request, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(AppointmentErrors.CustomerDoubleBooked, result.ErrorInfo);
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // REGRESSION (hợp nhất mô hình buffer): service 30' + BUFFER 15' (không styling) phải LƯU footprint
    // block-aligned = 60' (svc 1 block + buffer làm tròn LÊN 1 block), KHÔNG phải 30' hay 45'.
    // Nhờ vậy render lưới / IsSlotFree client / IsSlotValid server cùng thấy ca chiếm tới 10:00 -> hết dead-gap.
    [Fact]
    public async Task CreateBooking_ServiceCoBuffer_LuuEndTimeLamTronLenBlock()
    {
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(2026, 7, 25, 9, 0, 0, TimeSpan.FromHours(2)), // ngày tương lai, mốc block
            FullName = "Test Buffer",
            Phone = "017685992706",
            Email = "buffer@domain.de",
            Notes = "svc 30 + buffer 15"
        };

        SetupDbTransactionMock();

        // svc 30 / wait 0 / STYLING 0 / BUFFER 15 -> footprint: svc 1 block, sty Round(15/30)=1 block = 60'.
        var config = new ServiceTimeConfig(30, 0, 0, 15, 1, false, true, "35");
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(config));
        _appointmentRepoMock.Setup(x =>
                x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 24, 10, 0, 0, DateTimeKind.Utc));

        var customerId = Guid.NewGuid();
        _customerRepoMock.Setup(x => x.UpsertCustomerAsync(It.IsAny<Customer>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(customerId));
        _appointmentRepoMock.Setup(x => x.InsertAppointmentAsync(It.IsAny<Appointment>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(Guid.NewGuid()));

        var result = await _hairBookingService.CreateBookingAsync(request, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var start = request.StartTime.UtcDateTime;
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a =>
                a.StartTime == start &&
                a.ServiceEnd == start.AddMinutes(30) &&   // svc 1 block
                a.WaitingEnd == start.AddMinutes(30) &&   // wait 0 block
                a.EndTime == start.AddMinutes(60)),       // buffer làm tròn LÊN 1 block
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateBooking_Success_WhenPoolHasSlot_ShouldAllowLightServiceIntoLastSeatDuringChemicalOverlap()
    {
        // Arrange
        var serviceId = Guid.NewGuid();
        // Khách thứ 3 đặt lịch Cắt tóc lúc 14:30
        var request = new CreateBookingRequest
        {
            ServiceId = serviceId,
            StartTime = new DateTimeOffset(2026, 7, 15, 14, 00, 0, TimeSpan.FromHours(2)),
            FullName = "Khách Thứ Ba (Cắt tóc)",
            Phone = "017685992706",
            Email = "khach3@domain.de",
            Notes = "Dịch vụ nhẹ, lọt ghế cuối"
        };

        var (connectionMock, transactionMock) = SetupDbTransactionMock();

        _createBookingValidatorMock.Setup(x => x.ValidateAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        // Khách thứ 3 làm dịch vụ nhẹ: Cắt 30p, không chờ, sấy 15p
        var lightServiceConfig = new ServiceTimeConfig(30, 0, 15, 0, 1, false, true, "35");
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(lightServiceConfig));

        // ========================================================
        // 📐 BƯỚC 3: DỰNG BẢN ĐỒ TẢI - 2 CA HÓA CHẤT GỐI ĐẦU NHAU MẪU MỰC
        // ========================================================
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData
            (
                new DateTime(2026, 7, 15, 14, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 7, 15, 16, 0, 0, DateTimeKind.Utc), // Đang chiếm ghế chờ tại 14:30
                new DateTime(2026, 7, 15, 17, 00, 0, DateTimeKind.Utc),
                true,
                false,
                ChemistId // 2 ca hóa chất cũ dồn lên thợ hóa chất
            ),
            new AppointmentTimeData
            (
                StartTime: new DateTime(2026, 7, 15, 15, 00, 0, DateTimeKind.Utc),
                ServiceEnd: new DateTime(2026, 7, 15, 16, 00, 0, DateTimeKind.Utc),
                WaitingEnd: new DateTime(2026, 7, 15, 17, 00, 0, DateTimeKind.Utc), // Đang chiếm ghế chờ tại 14:30
                EndTime: new DateTime(2026, 7, 15, 17, 30, 0, DateTimeKind.Utc),
                IsChemical: true,
                IsCutting: false,
                StaffId: ChemistId
            ),
        }.AsReadOnly();

        _appointmentRepoMock.Setup(x =>
                x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));

        // Giả lập giờ Berlin hiện tại
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 15, 10, 0, 0, DateTimeKind.Utc));

        var customerId = Guid.NewGuid();
        _customerRepoMock.Setup(x =>
                x.UpsertCustomerAsync(It.IsAny<Customer>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(customerId));

        var expectedAppointmentId = Guid.NewGuid();
        _appointmentRepoMock.Setup(x =>
                x.InsertAppointmentAsync(It.IsAny<Appointment>(), It.IsAny<DbTransaction>(),
                    It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(expectedAppointmentId));

        // Act
        var result = await _hairBookingService.CreateBookingAsync(request, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess); // Khẳng định thuật toán tối ưu slot chạy đúng!

        // ========================================================
        // 🛡️ BỘ CỰC HẠN VERIFY - ĐẢM BẢO CHẶT CHẼ TỪNG MILI-GIÂY
        // ========================================================

        // 1. Kiểm tra xem Customer truyền vào Repo có đúng data đã qua PhoneHelper chuẩn hóa không
        _customerRepoMock.Verify(x => x.UpsertCustomerAsync(
            It.Is<Customer>(c => c.FullName == "Khách Thứ Ba (Cắt tóc)" && c.Phone == "+4917685992706"),
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);

        //  Kiểm tra các mốc thời gian được LƯU theo đúng BLOCK FOOTPRINT (hợp nhất mô hình 30'):
        //  config nhẹ (svc 30 / wait 0 / sty 15 / buf 0): svc=1 block (30'), wait=0, sty=Round(15/30)=1 block (30').
        //  -> ServiceEnd +30, WaitingEnd +0, EndTime +30 (sấy 15' làm tròn LÊN 1 block) = start+60.
        var expectedServiceEnd = request.StartTime.UtcDateTime.AddMinutes(30);
        var expectedWaitingEnd = expectedServiceEnd.AddMinutes(0);
        var expectedEndTime = expectedWaitingEnd.AddMinutes(30);

        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a =>
                a.CustomerId == customerId &&
                a.StaffId == CutterId && // Per-staff: ca cắt auto-gán sang thợ cắt còn rảnh (Chemist đang kẹt 2 ca hóa chất)
                a.ServiceId == request.ServiceId &&
                a.StartTime == request.StartTime.UtcDateTime &&
                a.ServiceEnd == expectedServiceEnd &&
                a.WaitingEnd == expectedWaitingEnd &&
                a.EndTime == expectedEndTime &&
                a.PriceAtBooking == "35" && // Giá niêm yết từ cấu hình
                a.NotesFromCustomer == "Dịch vụ nhẹ, lọt ghế cuối"
            ),
            It.IsAny<DbTransaction>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // 3. Đảm bảo luồng đi đúng Happy Path: Có Commit và TUYỆT ĐỐI KHÔNG ĐƯỢC Rollback
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}