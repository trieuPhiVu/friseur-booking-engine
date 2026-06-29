namespace FriseurBooking.Application.Features.Booking.Queries;

public record AvailableSlotsResponse
{
    public List<string> AvailableSlots { get; init; } = new();
}