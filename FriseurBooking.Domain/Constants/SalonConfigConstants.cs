namespace FriseurBooking.Domain.Constants;

public static class SalonConfigConstants
{
    // Quy mô nhân sự cứng của tiệm
    public const int TotalStaffOnShift = 3;

    // ===== LƯỚI THỜI GIAN =====
    // Ngày làm việc = 20 block × 30' (09:00–19:00). NGUỒN CHÂN LÝ DUY NHẤT cho cả Server Engine lẫn UI Scheduler.
    public const int TotalBlocksInDay = 20;

    // ===== LUẬT 3: KHUNG GIỜ VÀNG (ca siêu lớn) =====
    // Ca có TỔNG thời lượng >= ngưỡng này bắt buộc neo vào đầu ca sáng / đầu ca chiều / sát giờ đóng cửa
    // để không băm nát khoảng trống giữa ngày.
    public const int GoldenHourThresholdBlocks = 7;   // >= 3.5 tiếng
    public const int MorningAnchorBlock = 0;          // 09:00 — đầu ca sáng
    public const int AfternoonAnchorBlock = 9;        // 13:30 — đầu ca chiều
    // Mốc neo thứ 3 = sát giờ đóng cửa = TotalBlocksInDay - <số block của ca>, tính động theo từng ca.

    // ===== LUẬT 7 & 8: CHỐNG PHÂN MẢNH LỊCH =====
    public const int DeadGapBlocks = 1;               // Lỗ hổng đúng 1 block (30') kẹp giữa 2 ca bận = chết -> chặn
    public const int SmallServiceMaxBlocks = 4;       // Ca "nhỏ" < 4 block (< 2h) mới bị soi Luật 8
    public const int FarBookingDaysThreshold = 3;     // Đặt trước > 3 ngày = "từ xa"
    public const int HugeGapBlocks = 8;               // Khoảng trống liên tục >= 8 block (4h) = "mênh mông"
}