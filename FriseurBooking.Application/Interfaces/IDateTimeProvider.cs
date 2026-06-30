namespace FriseurBooking.Application.Interfaces;

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateTime GetBerlinNow();
}