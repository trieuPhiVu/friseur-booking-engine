using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IBookingService
{
    Task<Result<AvailableSlotsResponse>> GetAvailableSlotsAsync(GetAvailableSlotsRequest request, CancellationToken cancellationToken = default);
    Task<Result<Guid>> CreateBookingAsync(CreateBookingRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// (Ticket 10E) Tạo ca VÃNG LAI 1-chạm tại quầy: BookingContext=AdminOverride (thả L3/L7/L8),
    /// CHO double-book (đè pha active thợ đích vẫn ghi — Q1) nhưng GIỮ hard-constraint năng lực thợ
    /// (StaffNotCapable chặn hẳn — Q5). Re-validate trong Serializable tx làm chân lý cuối; ghi
    /// iswalkin=true + bookingsource='WalkIn'. Trả Id ca vừa tạo.
    /// </summary>
    Task<Result<Guid>> CreateWalkinBookingAsync(CreateWalkinBookingRequest request, CancellationToken cancellationToken = default);
}