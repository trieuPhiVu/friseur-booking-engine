using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IBookingService
{
    Task<Result<AvailableSlotsResponse>> GetAvailableSlotsAsync(GetAvailableSlotsRequest request);
}