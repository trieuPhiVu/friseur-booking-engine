using FriseurBooking.Application.Interfaces;

namespace FriseurBooking.Application.Services;

public class DateTimeProvider : IDateTimeProvider
{
    private static readonly TimeZoneInfo BerlinTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime GetBerlinNow()
    {
        // Tự động xử lý mượt mà cả giờ mùa đông lẫn mùa hè của Đức
        return TimeZoneInfo.ConvertTimeFromUtc(UtcNow, BerlinTimeZone);
    }
}