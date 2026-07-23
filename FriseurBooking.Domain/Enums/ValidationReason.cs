namespace FriseurBooking.Domain.Enums;

/// <summary>
/// Lý do một ô slot HỢP LỆ / BỊ CHẶN — thay cho bool trần, để Server (map Error) và
/// Client (tooltip viền đỏ) nói CHUNG một ngôn ngữ, đồng bộ 100% chân lý.
/// </summary>
public enum ValidationReason
{
    /// <summary>Ô hợp lệ hoàn toàn.</summary>
    Valid = 0,

    // --- HARD CONSTRAINTS (áp mọi bối cảnh) ---

    /// <summary>L1: ô rơi vào khung giờ đã trôi qua trong ngày.</summary>
    PastCutoff,

    /// <summary>L2/L6: tổng ca tràn qua giờ đóng cửa.</summary>
    AfterClosingTime,

    /// <summary>Per-staff (online): không còn thợ ĐÚNG NĂNG LỰC nào rảnh trọn khối active tại slot này.</summary>
    NoCapableStaffFree,

    /// <summary>Per-staff (admin targeted): thợ đích KHÔNG đủ năng lực cho dịch vụ này (VD kéo ca cắt lên thợ hóa chất).</summary>
    StaffNotCapable,

    /// <summary>Hard Constraint (Application/Client, 03B): 1 khách có 2 ca chồng giờ trong salon.</summary>
    CustomerDoubleBooked,

    /// <summary>
    /// Ô đích đã có ca khác kẹt trên CÙNG 1 cột thợ (thân thợ đó không rảnh trọn khối active).
    /// Từ mô hình per-staff, Server CŨNG trả lý do này khi Admin kéo-thả vào cột bận (TargetStaffId);
    /// client dùng chung cho preview kéo-thả -> đồng bộ 100% chân lý.
    /// </summary>
    StaffColumnBusy,

    // --- SOFT/PLACEMENT RULES (CHỈ áp cho SelfBooking) ---

    /// <summary>L3: ca ≥3.5h phải đặt đầu ca sáng/chiều/sát giờ đóng.</summary>
    GoldenHourViolation,

    /// <summary>L7: đặt vào giữa sẽ để lại khoảng chết 30'.</summary>
    CreatesDeadGap,

    /// <summary>L8: ca nhỏ đặt trước >3 ngày nhảy vào giữa khoảng trống mênh mông.</summary>
    FarFutureBigGap
}