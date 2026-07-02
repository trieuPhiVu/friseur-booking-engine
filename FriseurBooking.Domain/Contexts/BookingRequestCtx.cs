using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Contexts;

// Gom nhóm dữ liệu đầu vào của Request và cấu hình dịch vụ
public record BookingRequestCtx(
    int CutoffBlockIdx,
    int DaysUntilBooking,
    ServiceTimeConfig ServiceTimeConfig,
    AppointmentTimeSegment NewServiceSegment
);

