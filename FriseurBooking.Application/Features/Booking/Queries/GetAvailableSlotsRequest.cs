namespace FriseurBooking.Application.Features.Booking.Queries;

public record GetAvailableSlotsRequest
{
    public Guid ServiceId { get; init; }
    public DateOnly Date { get; init; }
}