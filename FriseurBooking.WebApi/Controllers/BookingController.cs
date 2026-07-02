using FluentValidation;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.WebApi.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace FriseurBooking.WebApi.Controllers;

[ApiController]
[Route("api/v1/public")]
public class BookingController(
    IBookingService bookingService) : ControllerBase
{
    // GET /api/public/services/{serviceId}/available-slots?date=2026-06-30
    [HttpGet("services/{serviceId:guid}/available-slots")]
    public async Task<IActionResult> GetAvailableSlots(
        [FromRoute] Guid serviceId, 
        [FromQuery] DateOnly date)
    {
        var request = new GetAvailableSlotsRequest { ServiceId = serviceId, Date = date };
        var result = await bookingService.GetAvailableSlotsAsync(request);
        return result.ToActionResult();
    }
    
    [HttpPost("booking/create")]
    public async Task<IActionResult> CreateBooking(
        [FromBody] CreateBookingRequest request, 
        CancellationToken cancellationToken)
    {
        var result = await bookingService.CreateBookingAsync(request, cancellationToken);
    
        // ToActionResult() tự động check:
        // - Nếu Success -> Trả về 200 OK kèm theo Guid của Appointment
        // - Nếu ValidationError -> Tự động nhả về 400 Bad Request kèm theo ma trận lỗi chi tiết để Blazor bóc tách nhuộm đỏ UI
        // - Nếu Failure nghiệp vụ (Slot bận, nghẽn dòng...) -> Trả về 400/422 kèm mã lỗi tiếng Đức
        return result.ToActionResult();
    }
}