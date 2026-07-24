using System.Data;
using System.Data.Common;
using FluentValidation;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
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

/// <summary>
/// Ticket 10E — tạo ca VÃNG LAI 1-chạm (CreateWalkinBookingAsync). Chốt chặn:
///  • Ghi iswalkin=true (Repo tự suy bookingsource='WalkIn') vào đúng thợ lễ tân chạm (không auto-gán).
///  • Q1 double-book: thợ đích đã kẹt ca (StaffColumnBusy) -> VẪN ghi (không chặn).
///  • Q5 lệch vai: preset cắt trên thợ không-cắt (StaffNotCapable) -> CHẶN hẳn, không insert.
///  • Re-validate trong Serializable tx; pha Service nhận EffectiveServiceMinutes (Q3).
///  • Khách gắn placeholder "Laufkundschaft" (upsert idempotent theo SĐT sentinel).
/// </summary>
public class HairBookingServiceTests_CreateWalkin
{
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock = new();
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock = new();
    private readonly Mock<ICustomerRepository> _customerRepoMock = new();
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock = new();
    private readonly Mock<IStaffRepository> _staffRepoMock = new();
    private readonly Mock<IValidator<GetAvailableSlotsRequest>> _getSlotsValidatorMock = new();
    private readonly Mock<IValidator<CreateBookingRequest>> _createBookingValidatorMock = new();
    private readonly Mock<IDateTimeProvider> _dateTimeMock = new();

    private static readonly Guid CutterId = Guid.NewGuid();
    private static readonly Guid ChemistId = Guid.NewGuid();

    private readonly IBookingService _sut;

    public HairBookingServiceTests_CreateWalkin()
    {
        // Roster: 1 thợ cắt + 1 thợ hóa chất -> Engine per-staff soi đúng vai thợ đích.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = CutterId, Name = "Hung", Title = "Meister", IsCutting = true },
                new() { Id = ChemistId, Name = "Mai", Title = "Farbspezialistin", IsChemical = true },
            }));

        // Tiệm vắng mặc định (không lịch cũ) — từng test tự nạp lại khi cần double-book.
        _appointmentRepoMock
            .Setup(x => x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>().AsReadOnly()));

        // "Bây giờ" = ngày TRƯỚC ngày đặt -> targetDate != today -> cutoff không chặn oan (đơn giản hóa test).
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 24, 10, 0, 0, DateTimeKind.Utc));

        _customerRepoMock.Setup(x => x.UpsertCustomerAsync(
                It.IsAny<Customer>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(Guid.NewGuid()));

        _appointmentRepoMock.Setup(x => x.InsertAppointmentAsync(
                It.IsAny<Appointment>(), It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(Guid.NewGuid()));

        _sut = new BookingService(
            _connectionFactoryMock.Object,
            _hairServiceRepoMock.Object,
            _customerRepoMock.Object,
            _appointmentRepoMock.Object,
            _staffRepoMock.Object,
            _getSlotsValidatorMock.Object,
            _createBookingValidatorMock.Object,
            _dateTimeMock.Object);
    }

    private (Mock<DbConnection> ConnectionMock, Mock<DbTransaction> TransactionMock) SetupDbTransactionMock()
    {
        var dbTransactionMock = new Mock<DbTransaction>();
        var dbConnectionMock = new Mock<DbConnection>();

        dbConnectionMock.Protected()
            .Setup<ValueTask<DbTransaction>>("BeginDbTransactionAsync",
                ItExpr.IsAny<IsolationLevel>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(dbTransactionMock.Object);

        _connectionFactoryMock.Setup(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(dbConnectionMock.Object);

        return (dbConnectionMock, dbTransactionMock);
    }

    private void SetupServiceConfig(Guid serviceId, ServiceTimeConfig config) =>
        _hairServiceRepoMock.Setup(x => x.GetServiceTimeConfigAsync(serviceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(config));

    private static CreateWalkinBookingRequest Request(Guid serviceId, Guid staffId, int serviceMinutes = 30) => new()
    {
        ServiceId = serviceId,
        StaffId = staffId,
        StartTime = new DateTimeOffset(2026, 7, 25, 9, 0, 0, TimeSpan.FromHours(2)), // CEST +2, mốc block 0
        ServiceMinutes = serviceMinutes,
    };

    // Ca cắt cũ trên CutterId 09:00–10:00 để tạo tình huống double-book đúng cột thợ.
    private static AppointmentTimeData ExistingCutOnCutter() => new(
        new DateTime(2026, 7, 25, 9, 0, 0),
        new DateTime(2026, 7, 25, 9, 30, 0),
        new DateTime(2026, 7, 25, 9, 30, 0),
        new DateTime(2026, 7, 25, 10, 0, 0),
        false, true, CutterId);

    [Fact]
    public async Task CreateWalkin_HappyPath_GhiIsWalkInTrue_DungThoDaCham_TrongSerializableTx()
    {
        var serviceId = Guid.NewGuid();
        SetupServiceConfig(serviceId, new ServiceTimeConfig(30, 0, 15, 15, 15, false, true, "35"));
        var (connectionMock, transactionMock) = SetupDbTransactionMock();

        var result = await _sut.CreateWalkinBookingAsync(Request(serviceId, CutterId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        // Ghi cờ walk-in TRUE + đúng thợ lễ tân đã chạm (KHÔNG auto-gán sang thợ khác).
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a => a.IsWalkIn && a.StaffId == CutterId),
            It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);

        // Re-validate + ghi phải nằm trong Serializable tx (chân lý cuối chống race pool).
        connectionMock.Protected().Verify<ValueTask<DbTransaction>>("BeginDbTransactionAsync", Times.Once(),
            ItExpr.Is<IsolationLevel>(l => l == IsolationLevel.Serializable), ItExpr.IsAny<CancellationToken>());
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateWalkin_GanKhachPlaceholderLaufkundschaft()
    {
        var serviceId = Guid.NewGuid();
        SetupServiceConfig(serviceId, new ServiceTimeConfig(30, 0, 15, 15, 15, false, true, "35"));
        SetupDbTransactionMock();

        var result = await _sut.CreateWalkinBookingAsync(Request(serviceId, CutterId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        _customerRepoMock.Verify(x => x.UpsertCustomerAsync(
            It.Is<Customer>(c => c.FullName == "Laufkundschaft"),
            It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // Q1: thợ đích đã kẹt ca (StaffColumnBusy) -> walk-in VẪN ghi (double-book có chủ đích).
    [Fact]
    public async Task CreateWalkin_DoubleBook_DeThoDangBan_VanGhi()
    {
        var serviceId = Guid.NewGuid();
        SetupServiceConfig(serviceId, new ServiceTimeConfig(30, 0, 15, 15, 15, false, true, "35"));
        _appointmentRepoMock
            .Setup(x => x.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(
                new List<AppointmentTimeData> { ExistingCutOnCutter() }.AsReadOnly()));
        var (_, transactionMock) = SetupDbTransactionMock();

        var result = await _sut.CreateWalkinBookingAsync(Request(serviceId, CutterId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a => a.IsWalkIn && a.StaffId == CutterId),
            It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // Q5: preset CẮT trên thợ HÓA CHẤT (không cắt) -> StaffNotCapable -> CHẶN, không insert (khác double-book).
    [Fact]
    public async Task CreateWalkin_LechVaiTho_ThiChanStaffNotCapable_KhongInsert()
    {
        var serviceId = Guid.NewGuid();
        SetupServiceConfig(serviceId, new ServiceTimeConfig(30, 0, 15, 15, 15, false, true, "35"));
        var (_, transactionMock) = SetupDbTransactionMock();

        // Chạm cột thợ hóa chất (ChemistId) nhưng preset là dịch vụ CẮT -> lệch vai.
        var result = await _sut.CreateWalkinBookingAsync(Request(serviceId, ChemistId), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(AppointmentErrors.StaffNotCapable, result.ErrorInfo);
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.IsAny<Appointment>(), It.IsAny<IDbTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // Q3: ±15' vào pha Service -> footprint block phản ánh EffectiveServiceMinutes (45' -> 2 block = 60').
    [Fact]
    public async Task CreateWalkin_EffectiveServiceMinutes_QuyDoiFootprintBlockDung()
    {
        var serviceId = Guid.NewGuid();
        // Config gốc svc=30, nhưng lễ tân +15' -> ServiceMinutes=45 -> ceil(45/30)=2 block = 60'.
        SetupServiceConfig(serviceId, new ServiceTimeConfig(30, 0, 0, 0, 3, false, true, "35"));
        SetupDbTransactionMock();

        var result = await _sut.CreateWalkinBookingAsync(Request(serviceId, CutterId, serviceMinutes: 45), CancellationToken.None);

        Assert.True(result.IsSuccess);
        _appointmentRepoMock.Verify(x => x.InsertAppointmentAsync(
            It.Is<Appointment>(a => (a.ServiceEnd - a.StartTime).TotalMinutes == 60),
            It.IsAny<DbTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
