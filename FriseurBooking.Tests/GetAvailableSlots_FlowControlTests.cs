using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;
using ValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;

namespace FriseurBooking.Tests;

public enum GetSlotsFailurePoint
{
    ValidationFails,
    ServiceConfigRepoFails,
    AppointmentsRepoFails
}

public class GetAvailableSlots_FlowControlTests
{
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<IValidator<GetAvailableSlotsRequest>> _getSlotsValidatorMock;
    private readonly Mock<IValidator<CreateBookingRequest>> _createBookingValidatorMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;

    // Roster per-staff: 1 thợ cắt + 1 thợ hóa chất -> test "full lịch" khóa được CẢ hai tủ.
    private static readonly Guid CutterId = Guid.NewGuid();
    private static readonly Guid ChemistId = Guid.NewGuid();

    private readonly IBookingService _hairBookingService;

    public GetAvailableSlots_FlowControlTests()
    {
        _connectionFactoryMock = new Mock<IDbConnectionFactory>();
        _hairServiceRepoMock = new Mock<IHairServiceRepository>();
        _customerRepoMock = new Mock<ICustomerRepository>();
        _appointmentRepoMock = new Mock<IAppointmentRepository>();
        _staffRepoMock = new Mock<IStaffRepository>();
        _getSlotsValidatorMock = new Mock<IValidator<GetAvailableSlotsRequest>>();
        _createBookingValidatorMock = new Mock<IValidator<CreateBookingRequest>>();
        _dateTimeMock = new Mock<IDateTimeProvider>();

        // Roster mặc định để Engine per-staff có cột dựng timeline.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = CutterId, Name = "Hung", Title = "Meister", IsCutting = true },
                new() { Id = ChemistId, Name = "Mai", Title = "Farbspezialistin", IsChemical = true },
            }));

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
    private void SetupHappyPathMocks()
    {
        // 1. Gác cổng: Validation luôn Pass
        _getSlotsValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<GetAvailableSlotsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FluentValidation.Results.ValidationResult());

        // 2. Repo lấy cấu hình dịch vụ
        var fakeConfig = new ServiceTimeConfig(30, 0, 0, 0, 2, false, true, "20");
        _hairServiceRepoMock
            .Setup(r => r.GetServiceTimeConfigAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken ct) => 
            {
                ct.ThrowIfCancellationRequested(); // <--- Đè cổ check token ở đây
                return Result<ServiceTimeConfig>.Success(fakeConfig);
            });
        
        // 3. Lịch cũ: Tiệm đang vắng hoe, không có ai đặt lịch trước
        _appointmentRepoMock
            .Setup(r => r.GetExistingAppointmentsAsync(It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));
    }

    // ==========================================
    // 🔴 MA TRẬN TEST 1: CÁC LUỒNG ĐỨT GÁNH TỪ SỚM
    // ==========================================
    [Theory]
    [InlineData(GetSlotsFailurePoint.ValidationFails)]
    [InlineData(GetSlotsFailurePoint.ServiceConfigRepoFails)]
    [InlineData(GetSlotsFailurePoint.AppointmentsRepoFails)]
    public async Task GetAvailableSlots_ShouldReturnFailure_WhenAnyGatewayFails(GetSlotsFailurePoint failurePoint)
    {
        // --- ARRANGE ---
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = new DateOnly(2026, 7, 6) };
        SetupHappyPathMocks();

        switch (failurePoint)
        {
            case GetSlotsFailurePoint.ValidationFails:
                // 1. Tạo lỗi giả lập cho FluentValidation
                var failures = new List<ValidationFailure>
                {
                    new ValidationFailure("Date", "Das Datum darf nicht in der Vergangenheit liegen.")
                };

                _getSlotsValidatorMock
                    .Setup(v => v.ValidateAsync(request, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new FluentValidation.Results.ValidationResult(failures)); // Trả về object chứa lỗi
                break;

            case GetSlotsFailurePoint.ServiceConfigRepoFails:
                _hairServiceRepoMock
                    .Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<ServiceTimeConfig>.Failure(RepoErrors.QueryServicesError));
                break;

            case GetSlotsFailurePoint.AppointmentsRepoFails:
                _appointmentRepoMock
                    .Setup(r => r.GetExistingAppointmentsAsync(request.Date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(
                        Result<IReadOnlyList<AppointmentTimeData>>.Failure(RepoErrors.ExistingAppointmentsFetchFailed));
                break;
        }

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeFalse();

        // 2. Kiểm tra chi tiết nếu rơi vào luồng rớt Validation
        if (failurePoint == GetSlotsFailurePoint.ValidationFails)
        {
            // CHUẨN HÓA 1: Kiểm tra mã Error định danh nằm ở thuộc tính Error (kế thừa từ class cha Result)
            result.ErrorInfo.Should().Be(Error.ValidationError);

            // CHUẨN HÓA 2: Kiểm tra chuỗi Message tổng hợp xem có gom đúng định dạng Property: ErrorMessage không
            result.Message.Should().Be("Date: Das Datum darf nicht in der Vergangenheit liegen.");

            // CHUẨN HÓA 3: Kiểm tra chi tiết mảng ValidationErrors bọc bên trong Result<T>
            result.ValidationErrors.Should().NotBeNull();
            result.ValidationErrors.Should().ContainSingle();

            // Đảm bảo phần tử đầu tiên chứa đúng dữ liệu gốc từ FluentValidation đổ qua
            var firstError = result.ValidationErrors[0];
            firstError.PropertyName.Should().Be("Date");
            firstError.ErrorMessage.Should().Be("Das Datum darf nicht in der Vergangenheit liegen.");
        }
    }

    // ==========================================
    // 🗄 KHO DATA CHO MA TRẬN LUỒNG THÀNH CÔNG
    // ==========================================
    public static IEnumerable<object[]> SuccessFlowTestData =>
        new List<object[]>
        {
            // ---------------------------------------------------------------------------------------------------------
            // SCENARIO 1: ĐẶT LỊCH NGÀY MAI (TƯƠNG LAI XA)
            // - Giả lập tại Đức đang là: 05/07/2026 lúc 10h00 sáng.
            // - Khách đặt cho ngày: 06/07/2026.
            // -> Kết quả: Ngày mai tiệm trống, full lịch từ sáng tới chiều (Ví dụ mốc 09:00, 09:30 phải mở bình thường).
            // ---------------------------------------------------------------------------------------------------------
            new object[]
            {
                new DateOnly(2026, 7, 6), // RequestDate (Ngày mai)
                new DateTime(2026, 7, 5, 10, 0, 0), // Fake Berlin Now (Hôm nay)
                Array.Empty<string>(), // Excluded: Không có slot nào bị cấm
                new[] { "09:00", "09:30", "13:00", "17:00" } // Included: Mấy giờ này phải mở ra cho khách đặt
            },

            // ---------------------------------------------------------------------------------------------------------
            // SCENARIO 2: ĐẶT LỊCH CHO CHÍNH NGÀY HÔM NAY (QUÁ KHỨ & LEAD TIME QUÉT SẠCH)
            // - Giả lập tại Đức đang là: 05/07/2026 lúc 14h15 chiều.
            // - Khách đặt cho ngày: ĐÚNG NGÀY HÔM NAY (05/07/2026).
            // -> Logic tính toán: 14:15 + 45 phút 
            //    + Toàn bộ slot từ 14:30 trở về trước (09:00, 10:00, 14:00, 14:30) bắt buộc phải bị NUỐT CHỬNG.
            //    + Các slot từ 15:00 trở đi (15:00, 15:30, 16:00...) phải hiện lên an toàn.đệm (Lead Time) = 15:00.
            // -> Kết quả: 
            // ---------------------------------------------------------------------------------------------------------
            new object[]
            {
                new DateOnly(2026, 7, 5), // RequestDate (Đúng ngày hôm nay)
                new DateTime(2026, 7, 5, 14, 15, 0), // Fake Berlin Now (Đang là 2h15 chiều)
                new[]
                {
                    "09:00", "09:30", "12:00", "14:00", "14:30"
                }, // Excluded: Quá khứ & Vi phạm Lead time (< 15:00)
                new[] { "15:30", "16:00", "16:30", "17:00", "17:30" } // Included: Lịch xả an toàn từ 15h00 đổ đi
            }
        };

    // ==========================================
    // 🟢 MA TRẬN TEST 2: LUỒNG THÀNH CÔNG VỚI TIME CONTROL
    // ==========================================
    [Theory]
    [MemberData(nameof(SuccessFlowTestData))]
    public async Task GetAvailableSlots_ShouldReturnCorrectSlots_BasedOnLeadTime(
        DateOnly requestDate,
        DateTime fakeBerlinNow,
        string[] expectedExcludedSlots,
        string[] expectedIncludedSlots)
    {
        // --- ARRANGE ---
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = requestDate };

        // Trải thảm đỏ cho các gateway chạy mượt
        SetupHappyPathMocks();

        // CHỐT CHẶN THỜI GIAN: Ép hệ thống nhận diện "Bây giờ tại Đức" là thời điểm giả lập của mình
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(fakeBerlinNow);

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // 1. Kiểm tra các slot PHẢI BỊ LOẠI BỎ (Quá khứ hoặc dính Lead Time 45p)
        if (expectedExcludedSlots.Length > 0)
        {
            result.Value.AvailableSlots.Should().NotContain(expectedExcludedSlots,
                "vì các mốc giờ này vi phạm quy tắc thời gian thực tại Đức.");
        }

        // 2. Kiểm tra các slot BẮT BUỘC PHẢI CÓ (Vùng an toàn)
        if (expectedIncludedSlots.Length > 0)
        {
            result.Value.AvailableSlots.Should().Contain(expectedIncludedSlots,
                "vì đây là những khoảng thời gian hoàn toàn hợp lệ và trống lịch.");
        }
    }

    [Fact]
    public async Task GetAvailableSlots_WhenSalonIsFullyBooked_ShouldReturnSuccessWithEmptySlots()
    {
        // --- ARRANGE ---
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = new DateOnly(2026, 7, 6) };
        SetupHappyPathMocks();

        // Ngày hẹn giả định đồng bộ với request
        var dateStart = new DateTime(2026, 7, 6, 9, 0, 0, DateTimeKind.Utc);
        var dateEnd = new DateTime(2026, 7, 6, 19, 0, 0, DateTimeKind.Utc);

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

        // Mock Repo trả về danh sách full lịch này
        _appointmentRepoMock
            .Setup(r => r.GetExistingAppointmentsAsync(request.Date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(fullyBookedAppointments));

        // Đóng băng giờ hệ thống ở ngày hôm trước (Mùng 5) để không bị dính Lead Time kiểm soát
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 7, 5, 10, 0, 0));

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should()
            .BeTrue("Luồng logic chạy đúng, hệ thống quét qua các khung giờ thấy full tải nên trả về mảng rỗng.");
        result.Value.AvailableSlots.Should().BeEmpty("Vì thợ và ghế trong tiệm đã bị đặt kín chỗ hoàn toàn.");
    }
    
    [Fact]
    public async Task GetAvailableSlots_WhenCancelled_ShouldThrowException()
    {
        // --- ARRANGE ---
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = new DateOnly(2026, 7, 6) };
    
        // BẮT BUỘC: Trải thảm đỏ để tránh các mock trả về null gây lỗi side-effect
        SetupHappyPathMocks();

        // Tạo một token đã kích hoạt hủy
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync(); 

        // --- ACT & ASSERT ---
        await FluentActions.Invoking(() => _hairBookingService.GetAvailableSlotsAsync(request, cts.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }
}