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

    /// <summary>L5: kẹt ghế cắt (chỉ 1 đầu cắt song song).</summary>
    CuttingLaneFull,

    /// <summary>L4: quá tải bôi thuốc/nhuộm song song (vượt MaxParallelSlots).</summary>
    ChemicalLaneFull,

    /// <summary>L6: hết nhân sự pha sấy/hoàn thiện (vượt TotalStaffOnShift).</summary>
    StaffPoolFull,

    /// <summary>Hard Constraint (Application/Client, 03B): 1 khách có 2 ca chồng giờ trong salon.</summary>
    CustomerDoubleBooked,

    // --- CLIENT-ONLY (chỉ tồn tại ở preview kéo-thả, Server KHÔNG bao giờ trả) ---

    /// <summary>
    /// CLIENT-ONLY (Ticket 03C): ô đích đã có ca khác trên CÙNG 1 cột thợ (không cho chồng khối
    /// trên một thợ — rule UX riêng của lưới kéo-thả). Server chỉ đếm pool toàn tiệm nên KHÔNG có
    /// khái niệm này; đây là lý do cuối cùng, xét sau mọi Hard Constraint đồng bộ với Server.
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