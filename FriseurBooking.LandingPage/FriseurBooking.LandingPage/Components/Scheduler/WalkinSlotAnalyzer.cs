using FriseurBooking.Domain.Entities.DTOs;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Ticket 10C — "bộ não" real-time của Quick Walk-in Popover.
/// Tính khả năng cắm 1 ca walk-in [start, start+minutes) vào lịch của MỘT thợ:
///  - còn trống bao lâu trước pha ACTIVE của ca kế (MaxActiveMinutes),
///  - có lồng gọn vào pha Ủ (Warten) của 1 ca cũ không (LandsInWaiting -> render IsNested),
///  - có đè lên pha active ca cũ không (OverlapsActive -> Skin double-booked).
///
/// THUẦN, không I/O, không state — chạy in-memory trên danh sách ca cùng thợ (đã có ở
/// SchedulerState.Appointments), nên popover phản hồi tức thì mỗi lần đổi chip / bấm ±15
/// mà KHÔNG round-trip DB. Soi gương <see cref="TimelineLayout.ActiveSegments"/> +
/// <see cref="TimelineLayout.FindWaitingHost"/> để giữ ĐÚNG CHÂN LÝ với engine layout & server.
/// </summary>
public static class WalkinSlotAnalyzer
{
    /// <param name="start">Mốc bắt đầu walk-in (giờ Berlin, đã snap 15').</param>
    /// <param name="minutes">Tổng thời lượng hiệu dụng (preset + delta ±15). Sàn 0.</param>
    /// <param name="sameStaffNeighbors">CÁC CA của ĐÚNG thợ đang xét (không lọc = kết quả rác).</param>
    public static WalkinFit Analyze(
        DateTimeOffset start, int minutes, IEnumerable<AppointmentTimelineDto> sameStaffNeighbors)
    {
        var neighbors = sameStaffNeighbors as IReadOnlyList<AppointmentTimelineDto>
                        ?? sameStaffNeighbors.ToList();
        var end = start.AddMinutes(Math.Max(0, minutes));

        // (1) Host pha Ủ để lồng — ĐỒNG LUẬT FindWaitingHost (start>=ServiceEnd && end<=WaitingEnd, gap ủ thật).
        var host = TimelineLayout.FindWaitingHost(start, end, neighbors);

        // (2) Mọi đoạn thợ BẬN THẬT của lân cận: Service + Styling (pha Ủ RẢNH -> KHÔNG tính).
        //     Không cần loại trừ host riêng: nếu ca lồng gọn (end<=WaitingEnd) thì tự nó không chạm
        //     pha Styling của host; khi kéo lố quá WaitingEnd, phần lố mới hiện thành overlap (đúng ý muốn).
        var active = neighbors
            .SelectMany(TimelineLayout.ActiveSegments)
            .Where(s => s.End > s.Start)
            .ToList();

        // (3) Runway trống tính từ start trước khi chạm pha active kế / giờ đóng cửa.
        //     start đã nằm trong 1 đoạn active -> không còn runway (0).
        var close = CloseOfDay(start);
        var startCovered = active.Any(s => s.Start <= start && start < s.End);
        var ceiling = startCovered
            ? start
            : active.Where(s => s.Start > start).Select(s => s.Start).Append(close).Min();
        if (ceiling > close) ceiling = close;
        var maxActive = (int)Math.Max(0, (ceiling - start).TotalMinutes);

        // (4) Tổng phút [start,end) đè lên pha active ca cũ.
        var overflow = (int)Math.Round(active.Sum(s => OverlapMinutes(start, end, s.Start, s.End)));

        return new WalkinFit(
            MaxActiveMinutes: maxActive,
            LandsInWaiting: host is not null && overflow == 0,
            HostId: host?.AppointmentId,
            OverlapsActive: overflow > 0,
            OverflowMinutes: overflow);
    }

    /// <summary>Giờ đóng cửa (19:00) cùng NGÀY và cùng offset với mốc đang xét.
    /// Giờ làm 09:00–19:00 không chạm mốc chuyển DST Berlin nên offset của start là hợp lệ.</summary>
    private static DateTimeOffset CloseOfDay(DateTimeOffset t)
        => new(t.Year, t.Month, t.Day, TimelineLayout.CloseHour, 0, 0, t.Offset);

    /// <summary>Số phút giao nhau của hai khoảng [s1,e1) và [s2,e2); 0 nếu không chạm.</summary>
    private static double OverlapMinutes(DateTimeOffset s1, DateTimeOffset e1, DateTimeOffset s2, DateTimeOffset e2)
    {
        var lo = s1 > s2 ? s1 : s2;
        var hi = e1 < e2 ? e1 : e2;
        var m = (hi - lo).TotalMinutes;
        return m > 0 ? m : 0;
    }
}

/// <summary>Kết quả phân tích 1 vị trí walk-in. Popover map thẳng vào <see cref="Banner"/> để chọn màu/chữ.</summary>
public readonly record struct WalkinFit(
    int MaxActiveMinutes,   // tối đa cắm được (phút) trước pha active kế / giờ đóng cửa
    bool LandsInWaiting,    // lọt trọn pha Ủ 1 ca cũ -> render IsNested (lùi NestInsetPx)
    Guid? HostId,           // ca host của pha Ủ (nếu LandsInWaiting)
    bool OverlapsActive,    // đè pha active ca cũ -> Skin double-booked
    int OverflowMinutes)    // số phút lố vào pha active
{
    /// <summary>Trạng thái hiển thị: rose (double-booked) > amber (nested) > xanh (ok).</summary>
    public WalkinBanner Banner => OverlapsActive
        ? WalkinBanner.DoubleBooked
        : LandsInWaiting ? WalkinBanner.Nested : WalkinBanner.Ok;
}

/// <summary>3 trạng thái banner của popover walk-in.</summary>
public enum WalkinBanner
{
    Ok,           // 🟢 Passt — {MaxActiveMinutes}m frei
    Nested,       // 🟡 Wird eingeschoben (Einwirkzeit)
    DoubleBooked, // 🔴 Überschneidet aktive Phase (+{OverflowMinutes}m)
}
