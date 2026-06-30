using FluentValidation;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.WebApi.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace FriseurBooking.WebApi.Controllers;

[ApiController]
[Route("api/v1/public")]
public class BookingController(
    IBookingService bookingService,
    IValidator<GetAvailableSlotsRequest> validator) : ControllerBase
{
    // GET /api/public/services/{serviceId}/available-slots?date=2026-06-30
    [HttpGet("services/{serviceId:guid}/available-slots")]
    public async Task<IActionResult> GetAvailableSlots(
        [FromRoute] Guid serviceId, 
        [FromQuery] DateOnly date)
    {
        var request = new GetAvailableSlotsRequest { ServiceId = serviceId, Date = date };
        
        var validationResult = await validator.ValidateAsync(request);
        if (!validationResult.IsValid)
        {
            return BadRequest(validationResult.ToDictionary());
        }
        var result = await bookingService.GetAvailableSlotsAsync(request);
        return result.ToActionResult();
    }
}