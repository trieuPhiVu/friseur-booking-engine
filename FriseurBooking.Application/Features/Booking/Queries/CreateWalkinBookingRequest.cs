namespace FriseurBooking.Application.Features.Booking.Queries;

/// <summary>
/// (Ticket 10E) Yêu cầu tạo ca VÃNG LAI 1-chạm tại quầy. KHÁC <see cref="CreateBookingRequest"/>:
/// KHÔNG gom thông tin khách (lễ tân chạm ô trống + chọn chip là xong) -> ca gắn vào 1 khách
/// placeholder "Laufkundschaft". Thợ ĐÍCH đã được lễ tân chạm (không auto-gán). Pha Service nhận
/// <see cref="ServiceMinutes"/> sau khi lễ tân ±15' (Q3); các pha còn lại + giá + năng lực đọc lại
/// từ cấu hình dịch vụ dưới DB (chân lý, không tin client).
/// </summary>
public class CreateWalkinBookingRequest
{
    /// <summary>Dịch vụ preset đã chọn (Id thật trong catalog) — để đọc cấu hình pha + giá + năng lực.</summary>
    public Guid ServiceId { get; init; }

    /// <summary>Thợ ĐÍCH lễ tân đã chạm (không Guid.Empty) — Engine soi đúng thân thợ này (năng lực + double-book).</summary>
    public Guid StaffId { get; init; }

    /// <summary>Giờ bắt đầu đã snap 15' (giờ Berlin mang offset) tại điểm chạm ô trống.</summary>
    public DateTimeOffset StartTime { get; init; }

    /// <summary>Pha Service hiệu dụng sau ±15' (sàn 15'); override phần svc của cấu hình gốc (Q3).</summary>
    public int ServiceMinutes { get; init; }
}
