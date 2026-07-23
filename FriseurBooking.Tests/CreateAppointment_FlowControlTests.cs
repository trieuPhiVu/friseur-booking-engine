using System.Data;
using System.Data.Common;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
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

public class CreateAppointment_FlowControlTests
{
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<IValidator<GetAvailableSlotsRequest>> _getSlotsValidatorMock;
    private readonly Mock<IValidator<CreateBookingRequest>> _createBookingValidatorMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;

    // 🔴 ĐƯA 2 MOCK NÀY LÊN THÀNH FIELD CỦA CLASS ĐỂ CÁC HÀM KHÁC DÙNG CHUNG
    private readonly Mock<DbConnection> _connectionMock;
    private readonly Mock<DbTransaction> _transactionMock;

    // Roster per-staff: 1 thợ cắt + 1 thợ hóa chất -> test "full lịch" khóa được CẢ hai tủ.
    private static readonly Guid CutterId = Guid.NewGuid();
    private static readonly Guid ChemistId = Guid.NewGuid();

    private readonly IBookingService _hairBookingService;

    public CreateAppointment_FlowControlTests()
    {
        _connectionFactoryMock = new Mock<IDbConnectionFactory>();
        _hairServiceRepoMock = new Mock<IHairServiceRepository>();
        _customerRepoMock = new Mock<ICustomerRepository>();
        _appointmentRepoMock = new Mock<IAppointmentRepository>();
        _staffRepoMock = new Mock<IStaffRepository>();
        _getSlotsValidatorMock = new Mock<IValidator<GetAvailableSlotsRequest>>();
        _createBookingValidatorMock = new Mock<IValidator<CreateBookingRequest>>();
        _dateTimeMock = new Mock<IDateTimeProvider>();

        // Khởi tạo Mock cho DB Infrastructure
        _connectionMock = new Mock<DbConnection>();
        _transactionMock = new Mock<DbTransaction>();

        // 🟢 Cấu hình mặc định cho FluentValidation để luôn IsValid = true (Happy Path)
        _getSlotsValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<GetAvailableSlotsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        _createBookingValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<CreateBookingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        // Roster mặc định để Engine per-staff auto-gán thợ hợp vai.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = CutterId, Name = "Hung", Title = "Meister", IsCutting = true },
                new() { Id = ChemistId, Name = "Mai", Title = "Farbspezialistin", IsChemical = true },
            }));

        // Mặc định: khách KHÔNG tự trùng lịch (Ticket 03B) -> flow-control cũ không vấp overlap.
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

    // ==========================================
    // 🛠 HÀM HELPER: TRẢI THẢM ĐỎ (HAPPY PATH)
    // ==========================================
    private void SetupCreateBookingHappyPathMocks()
    {
        // 1. Cấu hình đường ống dẫn DB Transaction thông qua Protected của Moq
        _connectionMock.Protected()
            .Setup<ValueTask<System.Data.Common.DbTransaction>>("BeginDbTransactionAsync",
                ItExpr.IsAny<IsolationLevel>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(_transactionMock.Object);

        _connectionFactoryMock
            .Setup(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_connectionMock.Object);

        // 2. Gác cổng thả cửa
        _createBookingValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<CreateBookingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FluentValidation.Results.ValidationResult());

        // 3. RAM Tiệm OK
        var fakeConfig = new ServiceTimeConfig(30, 0, 0, 0, 1, false, true, "20");
        _hairServiceRepoMock
            .Setup(r => r.GetServiceTimeConfigAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(fakeConfig));

        // 4. Lịch cũ trống trơn -> Domain chắc chắn pass
        _appointmentRepoMock
            .Setup(r => r.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));

        // 5. Lưu khách mượt - Dùng đúng thuộc tính _transactionMock của class
        _customerRepoMock
            .Setup(r => r.UpsertCustomerAsync(It.IsAny<Customer>(), _transactionMock.Object,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(Guid.NewGuid()));

        // 6. Lưu lịch hẹn mượt
        _appointmentRepoMock
            .Setup(r => r.InsertAppointmentAsync(It.IsAny<Appointment>(), _transactionMock.Object,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(Guid.NewGuid()));

        // 7. Giờ giấc chuẩn chỉ (Tránh dính đòn Lead Time)
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 5, 10, 0, 0));
    }

    [Fact]
    public async Task CreateBooking_ValidationFails_ShouldReturnValidationError_Immediately()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero),
            FullName = "Aga Xavier",
            Phone = "Số điện thoại tào lao", // Cố tình cho sai để validator bắt
            Email = "ban@test.com"
        };

        // Gọi thảm đỏ lên trước
        SetupCreateBookingHappyPathMocks();

        // BẺ KHỚP: Ép validator chặn đứng yêu cầu này lại
        var failures = new List<ValidationFailure>
            { new ValidationFailure("Phone", "Bitte geben Sie eine gültige deutsche Telefonnummer ein.") };
        _createBookingValidatorMock
            .Setup(v => v.ValidateAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult(failures));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();
        result.ErrorInfo.Should().Be(Error.ValidationError);
        result.Message.Should().Be("Phone: Bitte geben Sie eine gültige deutsche Telefonnummer ein.");
        result.ValidationErrors.Should().ContainSingle();

        // LUẬT PHÒNG THỦ: Vì rớt ngay từ vòng gửi xe nên TUYỆT ĐỐI không được đụng tới DB
        _connectionFactoryMock.Verify(x => x.CreateConnectionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateBooking_ServiceConfigRepoFails_ShouldReturnFailure_AndNeverCommit()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(), StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero),
            FullName = "Ban", Phone = "+4917685992706", Email = "ban@test.com"
        };
        SetupCreateBookingHappyPathMocks();

        _hairServiceRepoMock
            .Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Failure(RepoErrors.ServiceTimeConfigFetchFailed));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();
        result.ErrorInfo.Should().Be(RepoErrors.ServiceTimeConfigFetchFailed); // Khớp mã lỗi của Repo trả ra

        // LUẬT PHÒNG THỦ: Đường ống DB đã mở nhưng nửa đường đứt gánh -> TUYỆT ĐỐI không gọi Commit
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateBooking_ExistingAppointmentsRepoFails_ShouldReturnFailure_AndNeverCommit()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero),
            FullName = "Ban", Phone = "+49123456", Email = "ban@test.com"
        };
        SetupCreateBookingHappyPathMocks();

        _appointmentRepoMock
            .Setup(r => r.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                Result<IReadOnlyList<AppointmentTimeData>>.Failure(RepoErrors.ExistingAppointmentsFetchFailed));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();
        result.ErrorInfo.Should().Be(RepoErrors.ExistingAppointmentsFetchFailed);

        // LUẬT PHÒNG THỦ: Đứt gánh giữa đường -> TUYỆT ĐỐI không gọi Commit
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateBooking_Luong4_DomainSlotOccupied_ShouldReturnTimeSlotOccupiedError()
    {
        // --- ARRANGE ---
        // Khách đòi đặt lịch lúc 14:00 ngày mai (06/07/2026)
        var bookingTime = new DateTime(2026, 7, 6, 14, 0, 0, DateTimeKind.Utc);
        var request = new CreateBookingRequest
        {
            ServiceId = Guid.NewGuid(),
            StartTime = new DateTimeOffset(bookingTime, TimeSpan.Zero),
            FullName = "Ban", Phone = "+49123456", Email = "ban@test.com"
        };
        SetupCreateBookingHappyPathMocks();

        // GIẢ LẬP TIỆM FULL LỊCH TUYỆT ĐỐI: Băm nhỏ ra thành nhiều ca gối đầu nhau liên tục
        var fullyBookedAppointments = new List<AppointmentTimeData>();
        var baseDate = new DateTime(2026, 7, 6, 0, 0, 0, DateTimeKind.Utc);
        // Tiệm mở từ 9h (block 0) đến 19h (block 20). Ta nhồi liên tục mỗi tiếng 2 ca trùng nhau.
        for (int hour = 9; hour < 19; hour++)
        {
            var start = baseDate.AddHours(hour);
            var end = start.AddHours(1); // Ca kéo dài 1 tiếng

            // Bơm 2 ca trùng giờ để lấp đầy công suất tối đa của tiệm (Max = 2)
            fullyBookedAppointments.Add(new AppointmentTimeData(
                StartTime: start,
                ServiceEnd: end,
                WaitingEnd: end,
                EndTime: end,
                IsChemical: false,
                IsCutting: true, // Bật độc quyền cắt tóc để khóa chặt tủ cắt
                StaffId: CutterId // Dồn lên thân thợ cắt -> lấp kín mọi block của thợ cắt
            ));

            fullyBookedAppointments.Add(new AppointmentTimeData(
                StartTime: start,
                ServiceEnd: end,
                WaitingEnd: end,
                EndTime: end,
                IsChemical: true, // Bật hóa chất để khóa luôn tủ hóa chất
                IsCutting: false,
                StaffId: ChemistId // Dồn lên thân thợ hóa chất -> khóa nốt tủ hóa chất
            ));
        }

        _appointmentRepoMock
            .Setup(r => r.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(fullyBookedAppointments));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse("Vì slot này đã bị đặt kín chỗ, Domain Engine từ chối.");

        // Kiểm tra xem Service có trả ra đúng mã lỗi nghiệp vụ quy định không
        result.ErrorInfo.Should().Be(AppointmentErrors.TimeSlotOccupied);

        // Bảo vệ DB: Hết chỗ thì dừng, KHÔNG Commit
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
    
    [Fact]
    public async Task CreateBooking_Luong5_CustomerUpsertFails_ShouldReturnFailure_AndNeverCommit()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest { ServiceId = Guid.NewGuid(), StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero), FullName = "Ban", Phone = "+49123456", Email = "ban@test.com" };
        SetupCreateBookingHappyPathMocks();
        
        _customerRepoMock
            .Setup(r => r.UpsertCustomerAsync(It.IsAny<Customer>(), _transactionMock.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Failure(RepoErrors.CustomerUpsertFailed));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();
        result.ErrorInfo.Should().Be(RepoErrors.CustomerUpsertFailed);

        // LUẬT PHÒNG THỦ: Lỗi giữa chừng -> Không Commit
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
    
    [Fact]
    public async Task CreateBooking_Luong6_AppointmentInsertFails_ShouldCallRollbackExplicitly()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest { ServiceId = Guid.NewGuid(), StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero), FullName = "Ban", Phone = "+49123456", Email = "ban@test.com" };
        SetupCreateBookingHappyPathMocks();
        
        _appointmentRepoMock
            .Setup(r => r.InsertAppointmentAsync(It.IsAny<Appointment>(), _transactionMock.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Failure(RepoErrors.AppointmentInsertFailed));

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();
        result.ErrorInfo.Should().Be(RepoErrors.AppointmentInsertFailed);

        // LUẬT THÉP: Lỗi ở chặng này trong code của ông BẮT BUỘC phải kích hoạt RollbackAsync tường minh
        _transactionMock.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
    
    [Fact]
    public async Task CreateBooking_Luong7_HappyPath_ShouldCommitTransaction_AndReturnAppointmentId()
    {
        // --- ARRANGE ---
        var request = new CreateBookingRequest { ServiceId = Guid.NewGuid(), StartTime = new DateTimeOffset(2026, 7, 6, 14, 0, 0, TimeSpan.Zero), FullName = "Ban", Phone = "+49123456", Email = "ban@test.com" };
        SetupCreateBookingHappyPathMocks();

        // --- ACT ---
        var result = await _hairBookingService.CreateBookingAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeEmpty("Phải trả về ID của lịch hẹn vừa tạo thành công.");

        // LUẬT THÉP HẠ MÀN: Mọi thứ trơn tru thì bắt buộc phải Commit vào DB vĩnh viễn
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}