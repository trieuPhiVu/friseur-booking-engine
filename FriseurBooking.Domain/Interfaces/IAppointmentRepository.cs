using System.Data;
using System.Data.Common;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IAppointmentRepository
{
    // Chỉ lấy các khoảng thời gian bận của các lịch hẹn đã chốt trong ngày
    Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date, CancellationToken cancellationToken = default);
    Task<Result<Guid>> InsertAppointmentAsync(Appointment appointment, IDbTransaction transaction, CancellationToken cancellationToken = default);

    // Bốc trọn dữ liệu phẳng (INNER JOIN 4 bảng) trong khoảng thời gian vật lý để vẽ Live Scheduler Timeline
    Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetTimelineAppointmentsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);
}