namespace FriseurBooking.Application.Features.Booking.Queries;

public class CreateBookingRequest
{
    public Guid ServiceId { get; init; }
    public DateTimeOffset StartTime { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string? Notes { get; init; }
}