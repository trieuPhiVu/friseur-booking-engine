namespace FriseurBooking.Domain.Enums;

/// <summary>
/// Bối cảnh gọi bộ gác cổng lịch — quyết định tập luật nào được áp.
/// </summary>
public enum BookingContext
{
    /// <summary>
    /// Khách tự đặt online (Web). Áp ĐỦ 8 luật cứng: giữ khung lịch đẹp,
    /// chống nát tiệm (Golden Hour + chống phân mảnh L7/L8).
    /// </summary>
    SelfBooking = 0,

    /// <summary>
    /// Lễ tân / Anh Chủ thao tác tay (drag & drop). Thả lỏng Luật 3, 7, 8:
    /// toàn quyền dời ca, lấp gap, chấp nhận hở 30' đời thực.
    /// CHỈ còn gác Hard Constraint thực tế: cutoff quá khứ, giờ đóng cửa, Capacity (Cắt/Nhuộm/Sấy).
    /// </summary>
    AdminOverride = 1
}
