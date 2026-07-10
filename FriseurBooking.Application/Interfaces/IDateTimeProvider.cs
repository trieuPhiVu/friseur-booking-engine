namespace FriseurBooking.Application.Interfaces;

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateTime GetBerlinNow();
    TimeZoneInfo BerlinTimeZone { get; } // Thêm thuộc tính này
}