using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Contexts;

// Gom nhóm dữ liệu đầu vào của Request và cấu hình dịch vụ
public record BookingRequestCtx(
    int CutoffBlockIdx,
    int DaysUntilBooking,
    ServiceTimeConfig ServiceTimeConfig,
    AppointmentTimeSegment NewServiceSegment,
    // Bối cảnh gác cổng — mặc định KHÁCH ONLINE (đủ 8 luật). Admin drag&drop phải truyền AdminOverride.
    BookingContext Context = BookingContext.SelfBooking,
    // Thợ ĐÍCH khi Admin kéo-thả vào 1 cột cụ thể. null = luồng online "tìm bất kỳ thợ hợp vai còn rảnh".
    // Có giá trị -> Engine soi ĐÚNG thợ đó (năng lực + va chạm), khớp check per-column của client.
    Guid? TargetStaffId = null
);

