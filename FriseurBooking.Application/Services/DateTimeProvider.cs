using FriseurBooking.Application.Interfaces;

namespace FriseurBooking.Application.Services;

public class DateTimeProvider : IDateTimeProvider
{
    // Chuyển thành public để tầng ngoài dùng chung
    public TimeZoneInfo BerlinTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime GetBerlinNow()
    {
        // Tự động xử lý mượt mà cả giờ mùa đông lẫn mùa hè của Đức
        return TimeZoneInfo.ConvertTimeFromUtc(UtcNow, BerlinTimeZone);
    }
}