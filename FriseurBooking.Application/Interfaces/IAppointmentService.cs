using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IAppointmentService
{
    // Đại sứ múi giờ: nhận DateOnly từ UI Blazor, quy đổi biên độ ngày Berlin -> UTC,
    // gác cổng hiệu năng rồi bốc dữ liệu phẳng Timeline trả về cho tầng render.
    Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetDailyTimelineAsync(DateOnly targetDate,
        CancellationToken cancellationToken = default);
}
