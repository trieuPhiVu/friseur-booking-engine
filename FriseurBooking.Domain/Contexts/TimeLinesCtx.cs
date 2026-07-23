namespace FriseurBooking.Domain.Contexts;

/// <summary>
/// Timeline bận của MỘT thợ thật trong ngày. <see cref="Busy"/>[b] &gt; 0 nghĩa là thân thợ
/// đang kẹt ở block b — chỉ đánh dấu pha Service + Styling, pha Ủ (Waiting) để RẢNH nên ca
/// khác lồng vào được (mô hình 3-pha). Kèm cờ năng lực để lọc ứng viên theo vai trò dịch vụ.
/// </summary>
public record StaffTimeline(Guid StaffId, bool IsCutting, bool IsChemical, int[] Busy);

/// <summary>
/// Bản đồ tải PER-STAFF trên RAM: mỗi thợ thật 1 <see cref="StaffTimeline"/>.
/// Thay mô hình pool gộp cũ (3 mảng StaffTimeLine/Chemical/Cutting) — nay Engine soi từng thân
/// thợ, một ca chỉ hợp lệ khi có thợ ĐÚNG NĂNG LỰC còn rảnh trọn khối active.
/// </summary>
public record TimeLinesCtx(IReadOnlyList<StaffTimeline> Staff)
{
    /// <summary>Có BẤT KỲ thợ nào đang bận ở block idx không (dùng cho luật chống phân mảnh L7/L8).</summary>
    public bool AnyBusy(int idx) => Staff.Any(s => s.Busy[idx] > 0);
}
