using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IAppointmentService
{
    // Đại sứ múi giờ: nhận DateOnly từ UI Blazor, quy đổi biên độ ngày Berlin -> UTC,
    // gác cổng hiệu năng rồi bốc dữ liệu phẳng Timeline trả về cho tầng render.
    Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetDailyTimelineAsync(DateOnly targetDate,
        CancellationToken cancellationToken = default);

    // Kéo-thả Live Scheduler: gán thợ + tịnh tiến ca sang khung giờ mới trong 1 Serializable Transaction.
    // Re-validate slot bằng BookingEngine (8 tầng luật) trước khi ghi; khóa dòng ca đang kéo bằng FOR UPDATE.
    Task<Result> ReassignAndRescheduleAsync(Guid appointmentId, Guid staffId, DateTimeOffset newStartTime,
        CancellationToken cancellationToken = default);

    Task<Result> ChangeStatusAsync(Guid appointmentId, string newStatus,
        CancellationToken cancellationToken = default);
}