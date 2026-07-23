using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using FluentValidation;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;

namespace FriseurBooking.Tests;

public class HairBookingServiceTests_GetAvailableSlots
{
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<IValidator<GetAvailableSlotsRequest>> _getSlotsValidatorMock;
    private readonly Mock<IValidator<CreateBookingRequest>> _createBookingValidatorMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;

    // Mô hình per-staff: 1 THỢ đa năng (cắt + hóa chất) đại diện cho tài nguyên tiệm.
    // Ca cũ + ca mới đều dồn lên đúng thân thợ này -> tái hiện chân lý 3-pha (ca mới lồng vào pha Ủ).
    private static readonly Guid StylistId = Guid.NewGuid();

    private readonly IBookingService _hairBookingService;

    public HairBookingServiceTests_GetAvailableSlots()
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

        // Roster mặc định: 1 thợ đa năng -> Engine per-staff dựng đúng 1 cột tài nguyên tiệm.
        _staffRepoMock
            .Setup(r => r.GetActiveStaffAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<StaffDto>>.Success(new List<StaffDto>
            {
                new() { Id = StylistId, Name = "Hung", Title = "Meister", IsCutting = true, IsChemical = true },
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
    // 🟢 PHẦN 1: HAPPY PATH TESTS 
    // ==========================================
    [Fact]
    public async Task GetAvailableSlots_WhenShopIsEmpty_ShouldReturnAllSlots()
    {
        // 1. Lấy ngày thực tế của máy chạy test làm gốc (ở múi giờ Đức để đồng bộ)
        // Dùng múi giờ hệ thống của Đức (Hetzner VPS)
        var berlinTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var todayBerlin = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, berlinTimeZone);

        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(15, 0, 15, 0, 2, false, true, "20")));

        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));

        _dateTimeMock.Setup(dt => dt.GetBerlinNow()).Returns(todayBerlin);
        // Act
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();

        // Kiểm tra tính toàn vẹn của danh sách slot trả về
        result.Value.AvailableSlots.Should().HaveCount(19);
        result.Value.AvailableSlots.First().Should().Be("09:00");
        result.Value.AvailableSlots.Last().Should().Be("18:00");
    }

    [Fact]
    public async Task GetAvailableSlots_WhenShopIsEmpty_HasBufferZeit_ShouldReturnAllSlots()
    {
        // 1. Lấy ngày thực tế của máy chạy test làm gốc (ở múi giờ Đức để đồng bộ)
        // Dùng múi giờ hệ thống của Đức (Hetzner VPS)
        var berlinTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var todayBerlin = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, berlinTimeZone);

        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 0, 30, 15, 1, false, true, "50")));

        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));

        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(todayBerlin);
        // Act
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();

        // Kiểm tra tính toàn vẹn của danh sách slot trả về
        result.Value.AvailableSlots.Should().HaveCount(18);
        result.Value.AvailableSlots.First().Should().Be("09:00");
        result.Value.AvailableSlots.Last().Should().Be("17:30");
    }

    [Fact]
    public async Task GetAvailableSlots_WhenHasExistingChemicalAppointment_ShouldAllowInterleavedNormalService()
    {
        // --- ARRANGE ---
        // 1. Lấy ngày thực tế của máy chạy test làm gốc (ở múi giờ Đức để đồng bộ)
        // Dùng múi giờ hệ thống của Đức (Hetzner VPS)
        var berlinTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var todayBerlin = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, berlinTimeZone);

        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        // Cấu hình khách mới: Ca cắt tóc thường tốn 2 blocks (30p cắt, 30p sấy)
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 0, 30, 0, 1, false, true, "50")));

        // Giả lập lịch cũ: 1 ca Nhuộm bắt đầu từ 09:00 (Ô 0)
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: date.ToDateTime(new TimeOnly(9, 0)), // 09:00 (Bắt đầu vào thuốc)
                ServiceEnd: date.ToDateTime(new TimeOnly(10, 0)), // 10:00 (Vào thuốc xong, bắt đầu ủ)
                WaitingEnd: date.ToDateTime(new TimeOnly(11, 0)), // 11:00 (Ủ thuốc xong, bắt đầu gội sấy)
                EndTime: date.ToDateTime(new TimeOnly(11, 30)), // 11:30 (Hoàn thành, đi về)
                IsChemical: true,
                IsCutting: false,
                StaffId: StylistId
            )
        };

        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));

        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(todayBerlin);
        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();

        // Per-staff: ca cũ + ca mới cùng thân thợ đa năng. 09:00 KHÔNG còn hợp lệ (đè pha Service ca cũ,
        // không còn pool gộp cho song song). Đan-xen-vào-pha-Ủ vẫn giữ nguyên chân lý qua slot 10:00.
        result.Value.AvailableSlots.Should().HaveCount(14);
        // Kiểm tra các slot đan xen then chốt xuất hiện đúng như bộ test thực tế
        result.Value.AvailableSlots.Should().Contain("10:00"); // Chui vào pha chờ thuốc nhuộm
        result.Value.AvailableSlots.Should().Contain("11:30"); // Đặt ngay sau khi ca cũ vừa về

        result.Value.AvailableSlots.Should().NotContain("09:00"); // Đè pha Service ca cũ trên cùng thân thợ
        result.Value.AvailableSlots.Should().NotContain("09:30"); // Trùng pha đầu ca cũ
        result.Value.AvailableSlots.Should().NotContain("12:00"); // Bị gạt vì tạo phân mảnh 30p phía trước
    }

    [Fact]
    public async Task GetAvailableSlots_WhenSingleStylist_NewChemicalShouldAvoidConflictAtStylingPhase()
    {
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        // Khách mới: Đặt ca hóa chất mới tốn tổng cộng 3 blocks (1 block vào thuốc, 1 block chờ, 1 block sấy va pufferzeit)
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 30, 30, 15, 1, true, false, "95")));

        // Giả lập 1 ca hóa chất bắt đầu từ 09:00 (Ô 0)
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: date.ToDateTime(new TimeOnly(9, 0)), // 09:00 (Vào thuốc ca cũ)
                ServiceEnd: date.ToDateTime(new TimeOnly(10, 0)), // 10:00 (Xong pha đầu, chiếm ô 0 và ô 1)
                WaitingEnd: date.ToDateTime(new TimeOnly(11, 0)), // 11:00 (Pha giữa ngồi chờ ngấm thuốc, ô 2 và ô 3)
                EndTime: date.ToDateTime(new TimeOnly(11, 30)), // 11:30 (Pha cuối gội sấy)
                IsChemical: true,
                IsCutting: false,
                StaffId: StylistId
            )
        };
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));

        // --- ACT (Thực thi) ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT (Xác thực logic) ---
        result.IsSuccess.Should().BeTrue();
        // Per-staff (1 thân thợ): pha sấy ca mới không lồng nổi vào pha Service/Styling ca cũ -> 11 slot.
        result.Value.AvailableSlots.Should().HaveCount(11);

        // Cấm hoàn toàn dải từ 09:00 đến 11:00 vì thợ bị dính nghẽn cổ chai pha gội sấy lúc 11:00
        result.Value.AvailableSlots.Should().NotContain(new[] { "09:00", "09:30", "10:30" });

        // Hệ thống mở cửa an toàn từ 11:30 trở đi khi ca cũ đã cắp cặp đi về
        result.Value.AvailableSlots.Should().Contain(new[] { "11:30", "12:30", "13:00" });

        // Ca mới tốn 4 blocks (2 tiếng). Ô cuối cùng hợp lệ để bắt đầu là 17:00 (làm đến 19:00 về)
        result.Value.AvailableSlots.Should().Contain("17:00");
        result.Value.AvailableSlots.Should().NotContain("17:30");
    }

    [Fact]
    public async Task GetAvailableSlots_WhenMaxParallelSlotsIsTwo_TwoHeavyChemicalServicesShouldInterleavePerfectly()
    {
        // --- ARRANGE ---
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        // Khách mới: Đặt ca hóa chất lớn (Pha đầu 2 blocks = 60p | Pha giữa 2 blocks = 60p | Pha cuối 2 blocks = 60p)
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(60, 60, 60, 0, 1, true, false, "135")));

        // Giả lập lịch cũ: ĐÃ CÓ 1 ca hóa chất lớn y chang nằm chễm chệ lúc 09:00
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: date.ToDateTime(new TimeOnly(9, 0)), // 09:00 (Bắt đầu ca cũ - bôi thuốc chiếm ô 0, 1)
                ServiceEnd: date.ToDateTime(new TimeOnly(10,
                    0)), // 10:00 (Ca cũ chuyển sang u thuốc, ô 2, 3 thợ rảnh hóa chất)
                WaitingEnd: date.ToDateTime(new TimeOnly(11, 0)), // 11:00 (Ca cũ u xong, quay lại gội sấy chiếm ô 4, 5)
                EndTime: date.ToDateTime(new TimeOnly(12, 0)), // 12:00 (Ca cũ hoàn thành đi về)
                IsChemical: true,
                IsCutting: false,
                StaffId: StylistId
            )
        };

        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();

        // Per-staff (1 thân thợ hóa chất): ca mới chỉ lồng được vào pha Ủ ca cũ -> 9 slot.
        result.Value.AvailableSlots.Should().HaveCount(9);
        // 2. Tuyệt đối không chứa 09:00, 09:30 vì nghẽn pha đầu hóa chất ca cũ
        result.Value.AvailableSlots.Should().NotContain(new[] { "09:00", "09:30" });

        // 3. Khẳng định chân lý đan xen đỉnh cao hoạt động
        result.Value.AvailableSlots.Should().Contain("10:00");

        // 4. Minh chứng luật phân mảnh đã gạt giò khe hở chết 30p thành công
        result.Value.AvailableSlots.Should().NotContain("12:30");
    }

    [Fact]
    public async Task GetAvailableSlots_WhenShopIsEmpty_AndServiceIsSuperHeavy_ShouldOnlyReturnGoldenHourSlots()
    {
        // --- ARRANGE (Chuẩn bị bối cảnh) ---
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        // Cấu hình khách mới: Combo VIP ngốn 4 tiếng thô = 8 blocks tổng
        // Ví dụ: 2 tiếng pha đầu (4 blocks), 1 tiếng pha giữa (2 blocks), 1 tiếng pha cuối (2 blocks)
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(120, 60, 60, 0, 2, true, false, "135")));

        // Tiệm trống hoàn toàn, không có ai đặt lịch trước
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));

        // --- ACT (Thực thi) ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT (Xác thực logic) ---
        result.IsSuccess.Should().BeTrue();

        // 1. Hệ thống bắt buộc phải siết chặt, chỉ trả ra đúng duy nhất 2 slots
        result.Value.AvailableSlots.Should().HaveCount(3);

        // 2. Hai slots đó bắt buộc phải là Khung Giờ Vàng quy định trong code (ô 0 và ô 9)
        result.Value.AvailableSlots.Should().Contain(new[] { "09:00", "13:30", "15:00" });

        // 3. Đập tan hoàn toàn các slot lửng lơ ở giữa để bảo vệ dòng thời gian
        result.Value.AvailableSlots.Should().NotContain(new[] { "09:30", "10:00", "11:00", "14:00" });
    }

    // ==========================================
    // 🟢 PHẦN 2: EDGE CASE TESTS 
    // ==========================================
    [Fact]
    public async Task GetAvailableSlots_WhenBookingForToday_ShouldExcludePastSlotsAndRespectLeadTime()
    {
        // --- ARRANGE ---
        // Giả lập hôm nay là ngày 30/06/2026
        var today = new DateOnly(2026, 6, 30);
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = today };

        // Dịch vụ cắt tóc nhanh: 1 block (30 phút), không chemical, công suất tiệm = 2
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 0, 0, 0, 2, false, true, "20")));

        // Tiệm hoàn toàn trống lịch tĩnh trong DB vào ngày hôm nay
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(today, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));

        // GIẢ LẬP THỜI GIAN THỰC TẠI THỜI ĐIỂM TEST CHẠY: 
        // Giả sử bây giờ đang là 14:15 chiều tại Đức (tương đương Block Index 10 nếu 09:00 là ô 0)
        // Quy tắc Lead Time của tiệm: Khách online chỉ được đặt trước ít nhất 45 phút.
        // Vì vậy, mốc hợp lệ sớm nhất phải từ 15:30 trở đi.

        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(new DateTime(2026, 6, 30, 14, 15, 0));
        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();

        // Buổi sáng trống trơn ĐÁNG LẼ ra là được đặt, nhưng vì là QUÁ KHỨ nên PHẢI BỊ NUỐT CHỬNG!
        result.Value.AvailableSlots.Should().NotContain(new[] { "09:00", "09:30", "10:00", "11:30", "13:00", "14:00" });

        // Ngay cả mốc 14:30 và 15:00 cũng phải biến mất vì vi phạm khoảng đệm an toàn (Lead Time)
        result.Value.AvailableSlots.Should().NotContain(new[] { "14:30", "15:00" });

        // Hệ thống bắt đầu nhả lịch an toàn từ 15:30 trở đi cho đến cuối ngày
        result.Value.AvailableSlots.Should().Contain(new[] { "15:30", "16:00", "17:00" });
    }

    [Fact]
    public async Task GetAvailableSlots_OnDaylightSavingTimeTransition_ShouldNotShiftBlockIndices()
    {
        // --- ARRANGE ---
        // Ngày 25/10/2026 là ngày chuyển giao sang giờ mùa đông tại Đức (Ngày dài 25 tiếng)
        var dstDate = new DateOnly(2026, 10, 25);
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = dstDate };

        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 0, 0, 0, 1, false, true, "20")));

        // Giả lập lịch cũ: 1 ca đặt đúng lúc 09:00 sáng ngày DST
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: new DateTime(2026, 10, 25, 9, 0, 0, DateTimeKind.Unspecified),
                ServiceEnd: new DateTime(2026, 10, 25, 9, 30, 0, DateTimeKind.Unspecified),
                WaitingEnd: new DateTime(2026, 10, 25, 9, 30, 0, DateTimeKind.Unspecified),
                EndTime: new DateTime(2026, 10, 25, 9, 30, 0, DateTimeKind.Unspecified),
                IsChemical: false,
                IsCutting: true,
                StaffId: StylistId
            )
        };
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(dstDate, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));
        _dateTimeMock.Setup(x => x.GetBerlinNow())
            .Returns(new DateTime(2026, 10, 24, 12, 0, 0)); // Quét từ ngày hôm trước

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        // Slot 09:00 bắt buộc phải bị chặn do trùng, nhưng slot 09:30 phải mở ra chính xác, không bị lệch block nào
        result.Value.AvailableSlots.Should().NotContain("09:00");
        result.Value.AvailableSlots.Should().Contain("09:30");
    }

    [Fact]
    public async Task GetAvailableSlots_PufferZeitOfPreviousService_ShouldAllowInterleavingWithPhase2OfNewService()
    {
        // --- ARRANGE ---
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        // Khách mới: Đặt ca Nhuộm (Pha đầu cần thợ 30p, Pha giữa u thuốc khách tự ngồi 30p, Pha cuối sấy hoàn thiện 30p)
        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(30, 30, 30, 0, 1, true, false, "50")));

        // Lịch cũ: Đang có 1 ca cắt tóc chiếm dụng thợ từ 09:00 đến 09:30, và dính Pufferzeit dọn dẹp từ 09:30 đến 10:00
        // Như vậy thợ bận tay dọn dẹp từ 09:30 - 10:00 (staffTimeLine[1] = 1)
        var existingAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: date.ToDateTime(new TimeOnly(9, 0)),
                ServiceEnd: date.ToDateTime(new TimeOnly(9, 30)),
                WaitingEnd: date.ToDateTime(new TimeOnly(9, 30)),
                EndTime: date.ToDateTime(new TimeOnly(10, 0)), // Đuôi Pufferzeit nằm ở đây
                IsChemical: true,
                IsCutting: false,
                StaffId: StylistId
            )
        };
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(existingAppointments));
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(date.ToDateTime(new TimeOnly(6, 0)));

        // --- ACT ---
        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        // --- ASSERT ---
        result.IsSuccess.Should().BeTrue();

        // 1. Kiểm tra tổng số slot nhả ra (Siết ranh giới số lượng)
        // Tổng một ngày có 20 blocks (09:00 -> 18:30). Ca mới dài 3 blocks (1h30p) nên ô muộn nhất có thể đặt là 17:30 (Index 17).
        // Per-staff: ca cũ (Service ô 0 + đuôi Pufferzeit ô 1) chiếm trọn thân thợ ô 0–1 -> còn 15 slot hợp lệ.
        result.Value.AvailableSlots.Should().HaveCount(15);

        // 2. NHỮNG SLOT BẮT BUỘC PHẢI BỊ CHẶN VÀ ĐÁ VĂNG (CHỐNG LỌT LƯỚI BUG)
        // Slot 09:00: Bị loại vì đè pha đầu hóa chất song song với ca cũ ở ô Index 0
        result.Value.AvailableSlots.Should().NotContain("09:00");

        // Slot 09:30: Per-staff -> ô 1 là đuôi Pufferzeit ca cũ CHIẾM chính thân thợ -> KHÔNG còn đan xen được
        result.Value.AvailableSlots.Should().NotContain("09:30");

        // Slot 10:30: Bị loại vì Luật 7 (Phân mảnh) - Nếu đặt lúc 10:30 sẽ chừa lại đúng ô 10:00 trống trơ trọi cô đơn
        result.Value.AvailableSlots.Should().NotContain("10:30");

        // 3. NHỮNG SLOT CHIẾN LƯỢC BẮT BUỘC PHẢI MỞ (ĐẢM BẢO TỐI ƯU DOANH THU)
        // Slot 10:00: Hợp lệ hoàn hảo! Khách mới gối đầu khít rịt ngay sau khi ca cũ vừa cắp cặp đi về
        result.Value.AvailableSlots.Should().Contain("10:00");

        // Slot 11:00: Hợp lệ! Vì chừa ra khoảng trống lớn 60 phút phía trước (ô 10:00 và 10:30), tha hồ nhận thêm ca cắt tóc khác
        result.Value.AvailableSlots.Should().Contain("11:00");

        // Biên cuối ngày: Ca mới tốn 3 blocks (1 tiếng 30 phút). Ô cuối cùng có thể đặt là 17:30 (làm tới 19:00 đóng cửa)
        result.Value.AvailableSlots.Should().Contain("17:30");
        result.Value.AvailableSlots.Should().NotContain("18:00");
    }

    // ==========================================
    // 🐛 REGRESSION: cutoff KHÔNG được wrap qua nửa đêm
    // TimeOnly.AddMinutes(45) từng làm 23:30 -> 00:15 -> block ÂM -> nhả nhầm toàn bộ slot đã qua.
    // ==========================================
    [Fact]
    public async Task GetAvailableSlots_KhiSat23h_KhongNhaSlotDaQua()
    {
        // Giờ Đức 23:30 hôm nay, khách đặt CHO CHÍNH hôm nay -> lead 45p đẩy sang 00:15 ngày mai -> hết slot.
        var berlinNow = new DateTime(2026, 7, 20, 23, 30, 0, DateTimeKind.Unspecified);
        var date = DateOnly.FromDateTime(berlinNow);
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(15, 0, 15, 0, 2, false, true, "20")));
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));
        _dateTimeMock.Setup(dt => dt.GetBerlinNow()).Returns(berlinNow);

        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        result.IsSuccess.Should().BeTrue();
        result.Value.AvailableSlots.Should().BeEmpty();   // 23:30 -> cả ngày đã qua -> KHÔNG slot nào
    }

    [Fact]
    public async Task GetAvailableSlots_DatSangSomChoHomNay_ChanBlockDaQuaVaMoBlockConLai()
    {
        // Đối chứng: 09:00 hôm nay + lead 45p = 09:45 (CÙNG ngày) -> chỉ chặn 09:00/09:30, mở từ 10:00.
        var berlinNow = new DateTime(2026, 7, 20, 9, 0, 0, DateTimeKind.Unspecified);
        var date = DateOnly.FromDateTime(berlinNow);
        var request = new GetAvailableSlotsRequest { ServiceId = Guid.NewGuid(), Date = date };

        _hairServiceRepoMock.Setup(r => r.GetServiceTimeConfigAsync(request.ServiceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ServiceTimeConfig>.Success(new ServiceTimeConfig(15, 0, 15, 0, 2, false, true, "20")));
        _appointmentRepoMock.Setup(r => r.GetExistingAppointmentsAsync(date, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimeData>>.Success(new List<AppointmentTimeData>()));
        _dateTimeMock.Setup(dt => dt.GetBerlinNow()).Returns(berlinNow);

        var result = await _hairBookingService.GetAvailableSlotsAsync(request);

        result.IsSuccess.Should().BeTrue();
        result.Value.AvailableSlots.Should().NotContain("09:00");
        result.Value.AvailableSlots.Should().NotContain("09:30");
        result.Value.AvailableSlots.Should().Contain("10:00");
    }
}