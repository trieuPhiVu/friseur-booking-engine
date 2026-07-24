using System.Globalization;
using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Entities.DTOs;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Toàn bộ toán học TRỤC TỌA ĐỘ của Timeline nằm gọn ở đây (pure, không I/O):
/// quy đổi mốc giờ Berlin -> px theo trục Y, và xếp lane chống chồng khối theo trục X.
/// Hằng số bám đúng domain: mở cửa 09:00, 20 block x 30' (xem AppointmentTimeSegment.OpenHour).
/// </summary>
public static class TimelineLayout
{
    public const int OpenHour = 9;        // Giờ mở cửa tiệm (đồng bộ Domain OpenHour)
    // TRỎ THẲNG nguồn chân lý domain (SalonConfigConstants) -> lưới UI & Server Engine không bao giờ lệch số block.
    public const int TotalBlocks = SalonConfigConstants.TotalBlocksInDay;    // 20 block/ngày
    public const int BlockMinutes = 30;   // mỗi block 30 phút
    public const int BlockHeightPx = 64;  // chiều cao 1 block trên màn -> 1 tiếng = 128px

    public const int CloseHour = OpenHour + TotalBlocks * BlockMinutes / 60; // 19:00
    public const int GridHeightPx = TotalBlocks * BlockHeightPx;

    // Số px cho mỗi phút -> dùng để quy đổi mọi mốc giờ sang toạ độ dọc
    public const double PixelsPerMinute = (double)BlockHeightPx / BlockMinutes;

    /// <summary>Số phút tính từ lúc mở cửa (09:00) đến mốc giờ Berlin cho trước.</summary>
    public static double MinutesFromOpen(DateTimeOffset berlinTime)
        => (berlinTime.Hour - OpenHour) * 60 + berlinTime.Minute + berlinTime.Second / 60.0;

    /// <summary>Toạ độ Y (px) của một mốc bắt đầu, đã kẹp không cho tràn mép trên.</summary>
    public static double TopPx(DateTimeOffset start)
        => Math.Max(0, MinutesFromOpen(start)) * PixelsPerMinute;

    /// <summary>Chiều cao (px) của một đoạn [from -> to], tối thiểu 0.</summary>
    public static double SpanPx(DateTimeOffset from, DateTimeOffset to)
        => Math.Max(0, (to - from).TotalMinutes) * PixelsPerMinute;

    /// <summary>
    /// Toạ độ Y của vạch "bây giờ" (đỏ) — chỉ trả về khi đang xem đúng ngày hôm nay
    /// và thời điểm hiện tại nằm trong khung giờ mở cửa; ngược lại null (không vẽ vạch).
    /// </summary>
    public static double? NowLineTopPx(DateOnly viewingDate, DateTimeOffset berlinNow)
    {
        if (DateOnly.FromDateTime(berlinNow.DateTime) != viewingDate) return null;
        var minutes = MinutesFromOpen(berlinNow);
        if (minutes < 0 || minutes > TotalBlocks * BlockMinutes) return null;
        return minutes * PixelsPerMinute;
    }

    // ==========================================================
    // TOÁN NGHỊCH ĐẢO px -> block/time (Ticket 02b — Drag & Drop snap).
    // Tất cả PURE, không I/O, không side-effect. Đảo ngược đúng TopPx/PixelsPerMinute
    // -> ghost đặt TRÙNG KHÍT khối thật, không tự chế công thức.
    // ==========================================================

    /// <summary>
    /// Y(px, ĐÃ trừ offset lưới) -> chỉ số Ô 30' đang trỏ tới. Trả -1 nếu y phi số (coi như ngoài lưới).
    /// - Chia thẳng BlockHeightPx (lũy thừa 2 -> chính xác tuyệt đối), KHÔNG qua PixelsPerMinute
    ///   (=64/30 lặp vô hạn nhị phân -> lệch 1 block tại điểm giáp ranh).
    /// - Floor (không Round): trỏ vào đâu trong ô thì snap về ĐẦU ô đó = khớp trực giác "thả vào ô này".
    /// - Chặn NaN/Infinity TRƯỚC khi cast: (int)NaN = int.MinValue sẽ rò giá trị rác ra ngoài.
    /// </summary>
    public static int BlockFromTopPx(double y)
    {
        if (double.IsNaN(y) || double.IsInfinity(y)) return -1;
        return (int)Math.Floor(y / BlockHeightPx);
    }

    /// <summary>Block có tư cách làm ĐIỂM BẮT ĐẦU: 0..TotalBlocks-1
    /// (block == TotalBlocks = 19:00 giờ đóng cửa -> không còn chỗ bắt đầu).</summary>
    public static bool IsStartBlock(int block) => block >= 0 && block < TotalBlocks;

    /// <summary>Y mép trên khối preview theo block đã snap — TRÙNG KHÍT TopPx(StartOfBlock(...)).</summary>
    public static double PreviewTopPx(int block) => block * (double)BlockHeightPx;

    /// <summary>
    /// Dựng mốc bắt đầu Berlin từ block, gắn đúng offset DST của ngày.
    /// PRECONDITION: IsStartBlock(block) — caller (coordinator, tại trust boundary) phải chặn miền TRƯỚC;
    ///   gọi sai miền = lỗi lập trình (block*30 tràn int / AddMinutes ném), KHÔNG defend ở đây để hàm rẻ.
    /// TZ nhận qua tham số (Clock.BerlinTimeZone) -> KHÔNG hardcode "Europe/Berlin" (vỡ trên Windows).
    /// INVARIANT (DST): giờ làm 09:00–19:00 KHÔNG bao giờ chạm mốc chuyển DST Berlin (02:00–03:00),
    ///   nên wall luôn hợp lệ & không nhập nhằng -> GetUtcOffset xác định, ctor không ném
    ///   (wall.Kind == Unspecified -> new DateTimeOffset(wall, offset) không tự validate DST).
    /// </summary>
    public static DateTimeOffset StartOfBlock(DateOnly date, int block, TimeZoneInfo berlinTz)
    {
        var wall = date.ToDateTime(TimeOnly.MinValue)          // Kind=Unspecified = giờ treo tường Berlin
                       .AddMinutes(OpenHour * 60 + block * BlockMinutes);
        return new DateTimeOffset(wall, berlinTz.GetUtcOffset(wall));
    }

    /// <summary>Y(px) -> thời gian thực; null nếu block ngoài dải bắt đầu hợp lệ.</summary>
    public static DateTimeOffset? TimeFromDropY(DateOnly date, double y, TimeZoneInfo berlinTz)
    {
        var block = BlockFromTopPx(y);
        return IsStartBlock(block) ? StartOfBlock(date, block, berlinTz) : null;
    }

    // ==========================================================
    // SNAP 15' CHO CLICK-TẠO WALK-IN (Ticket 10A).
    // Lưới engine tư duy block 30' (BlockFromTopPx), nhưng walk-in cho phép cắm mịn hơn ở mốc 15'
    // -> KHÔNG tái dùng BlockFromTopPx (floor 30') mà quy px -> phút -> snap về bội số 15 gần nhất.
    // Layout card vẫn theo PHÚT TUYỆT ĐỐI (TopPx/SpanPx) nên mốc 15' render khít, không lệch trục Y.
    // ==========================================================

    public const int WalkinSnapMinutes = 15;   // độ phân giải click walk-in (mịn gấp đôi block 30')

    /// <summary>
    /// Dựng mốc Berlin từ SỐ PHÚT kể từ giờ mở cửa (đồng công thức <see cref="StartOfBlock"/> nhưng theo phút).
    /// Giờ làm 09:00–19:00 không chạm mốc chuyển DST Berlin -> offset xác định, ctor không ném.
    /// </summary>
    public static DateTimeOffset StartOfMinute(DateOnly date, int minutesFromOpen, TimeZoneInfo berlinTz)
    {
        var wall = date.ToDateTime(TimeOnly.MinValue)          // Kind=Unspecified = giờ treo tường Berlin
                       .AddMinutes(OpenHour * 60 + minutesFromOpen);
        return new DateTimeOffset(wall, berlinTz.GetUtcOffset(wall));
    }

    /// <summary>
    /// Y(px trong vùng lưới) -> mốc bắt đầu walk-in đã SNAP 15'. null nếu snap ra ngoài dải bắt đầu hợp lệ
    /// (sau 18:45 = không còn 15' trước giờ đóng cửa) hoặc y phi số. y âm kẹp về 0 (mép trên = 09:00).
    /// </summary>
    public static DateTimeOffset? TimeFromClickY(DateOnly date, double y, TimeZoneInfo berlinTz)
    {
        if (double.IsNaN(y) || double.IsInfinity(y)) return null;

        var rawMinutes = Math.Max(0, y) / PixelsPerMinute;
        var snapped = (int)(Math.Round(rawMinutes / WalkinSnapMinutes, MidpointRounding.AwayFromZero) * WalkinSnapMinutes);

        // Điểm bắt đầu hợp lệ: còn ĐỦ 1 nhịp 15' trước giờ đóng cửa (18:45 là mốc cuối).
        var lastStart = TotalBlocks * BlockMinutes - WalkinSnapMinutes;   // 585' = 18:45
        if (snapped > lastStart) return null;

        return StartOfMinute(date, snapped, berlinTz);
    }

    /// <summary>Chỉ số Ô 30' CHỨA một mốc giờ Berlin (floor từ giờ mở cửa).
    /// Dùng suy "block gốc" của ca đang kéo cho Magnet Snap (Ticket 02d).</summary>
    public static int BlockOf(DateTimeOffset berlinTime)
        => (int)Math.Floor(MinutesFromOpen(berlinTime) / BlockMinutes);

    /// <summary>Block mốc "bây giờ" (Berlin) — mirror cutoffBlockIdx của 02c. Kéo vào block &lt; cutoff = quá khứ.
    /// KHÔNG áp 45p lead time (rule khách online); lễ tân được xếp sát block hiện tại.</summary>
    public static int CutoffBlock(DateTimeOffset berlinNow) => BlockOf(berlinNow);

    /// <summary>Ca dài <paramref name="duration"/> bắt đầu ở startBlock có kịp kết thúc trước giờ đóng cửa?
    /// Đo bằng PHÚT thực (không ceil) -> ca 45' không bị chặn oan ở slot cuối buổi.</summary>
    public static bool FitsBeforeClose(int startBlock, TimeSpan duration)
        => startBlock * BlockMinutes + duration.TotalMinutes <= TotalBlocks * BlockMinutes;

    /// <summary>
    /// Format số cho chuỗi CSS luôn dùng dấu chấm thập phân (InvariantCulture) —
    /// tránh app chạy culture de-DE sinh ra "12,5px" làm vỡ style.
    /// </summary>
    public static string Px(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Nhãn giờ cho từng dòng trục Y: 09:00, 09:30, ... 18:30.</summary>
    public static IEnumerable<string> RowLabels()
    {
        for (var i = 0; i < TotalBlocks; i++)
        {
            var totalMinutes = i * BlockMinutes;
            var hour = OpenHour + totalMinutes / 60;
            var minute = totalMinutes % 60;
            yield return $"{hour:00}:{minute:00}";
        }
    }

    /// <summary>Trần số thẻ được XẾP CHỒNG (cascade) hiển thị trên màn trong 1 cụm trùng giờ.
    /// = "Thẻ chính + 1 thẻ đè lên". Ca thứ 3 trở đi KHÔNG render -> gộp vào badge "+N" trên thẻ thứ 2.
    /// Cứng ở 2 để màn nhỏ (tablet/laptop) không bị chồng nhiều lớp làm tràn lề / che lịch.</summary>
    public const int MaxCascadeCards = 2;

    /// <summary>
    /// Xếp CASCADE cho các ca TRONG CÙNG 1 cột thợ theo từng CỤM TRÙNG GIỜ (thay cho lane-split cũ
    /// "chia đôi cột" gây dạt-phải + co width). Trong mỗi cụm (đã sắp theo giờ bắt đầu):
    ///  - index 0 = thẻ chính (đáy), index 1 = thẻ đè lên (offset dọc + z cao hơn ở lớp view).
    ///  - Từ ca thứ 3 (index >= MaxCascadeCards): KHÔNG render; số dư dồn vào <see cref="PositionedAppointment.OverflowItems"/>
    ///    của thẻ index 1 -> badge "+N" mở popover.
    ///  - Ca đứng một mình một khung giờ -> cụm chỉ có nó -> index 0, full bề ngang (không offset, không badge).
    /// </summary>
    public static IReadOnlyList<PositionedAppointment> PackCascade(IEnumerable<AppointmentTimelineDto> items)
    {
        var ordered = items.OrderBy(a => a.StartTime).ThenBy(a => a.EndTime).ToList();
        var result = new List<PositionedAppointment>(ordered.Count);
        foreach (var cluster in ClusterByOverlap(ordered))
            EmitCascade(result, cluster, (dto, _) => new PositionedAppointment(dto, Lane: 0, LaneCount: 1));
        return result;
    }

    /// <summary>Gom danh sách ĐÃ SẮP THEO START thành các cụm liên thông trùng giờ:
    /// ca mới chạm cụm đang mở (start &lt; mốc kết thúc muộn nhất) -> cùng cụm; ngược lại chốt cụm, mở cụm mới.</summary>
    private static IEnumerable<List<AppointmentTimelineDto>> ClusterByOverlap(IReadOnlyList<AppointmentTimelineDto> orderedByStart)
    {
        var cluster = new List<AppointmentTimelineDto>();
        var maxEnd = DateTimeOffset.MinValue;
        foreach (var a in orderedByStart)
        {
            if (cluster.Count > 0 && a.StartTime >= maxEnd)
            {
                yield return cluster;
                cluster = new List<AppointmentTimelineDto>();
                maxEnd = DateTimeOffset.MinValue;
            }
            cluster.Add(a);
            if (a.EndTime > maxEnd) maxEnd = a.EndTime;
        }
        if (cluster.Count > 0) yield return cluster;
    }

    /// <summary>Phát cascade cho 1 cụm trùng giờ (đã sắp theo start) vào <paramref name="sink"/>:
    /// tối đa <see cref="MaxCascadeCards"/> thẻ; thẻ cuối được render ôm phần dư làm OverflowItems (badge "+N").
    /// <paramref name="make"/> dựng khung PositionedAppointment gốc (backbone hay ca lồng); CascadeIndex/OverflowItems
    /// do hàm này ghi đè -> logic cap/badge tập trung 1 chỗ.</summary>
    private static void EmitCascade(
        List<PositionedAppointment> sink,
        IReadOnlyList<AppointmentTimelineDto> cluster,
        Func<AppointmentTimelineDto, int, PositionedAppointment> make)
    {
        for (var i = 0; i < cluster.Count && i < MaxCascadeCards; i++)
        {
            // Thẻ cuối trong hạn cap ôm toàn bộ ca bị ẩn -> badge "+N", click mở popover.
            IReadOnlyList<AppointmentTimelineDto>? overflow =
                (i == MaxCascadeCards - 1 && cluster.Count > MaxCascadeCards)
                    ? cluster.Skip(MaxCascadeCards).ToList()
                    : null;

            sink.Add(make(cluster[i], i) with { CascadeIndex = i, OverflowItems = overflow });
        }
    }

    /// <summary>
    /// Xếp NHẬN-PHA (Ticket 04A) + CASCADE: phản chiếu occupancy của BookingEngine
    /// (thợ chỉ bận ở pha Service + Styling, RẢNH suốt pha Ủ). Ca ngắn "lồng gọn" vào pha Ủ của ca hóa chất
    /// KHÔNG ép host co width — chỉ nổi thụt lề đè lên băng Warten.
    ///
    /// Chiến lược:
    ///  1. Nhận diện ca lồng: active(B) ⊆ gap(A) với A có pha Ủ thật, và B KHÔNG đụng pha active của ca khác
    ///     cùng cột (gate chống che giấu trùng thợ thật).
    ///  2. Xương sống: <see cref="PackCascade"/> cho các ca KHÔNG lồng -> cụm trùng giờ xếp CHỒNG (cap 2 + badge)
    ///     thay vì chia đôi cột.
    ///  3. Ca lồng: cho phép NHIỀU khách/gap (bỏ giới hạn v1). Gom theo host, các ca lồng tuần tự tự tách theo
    ///     TRỤC DỌC (mỗi cụm 1 ca -> index 0); nếu hi hữu 2 ca lồng chạm giờ nhau thì cũng cascade + badge.
    /// </summary>
    public static IReadOnlyList<PositionedAppointment> PackLanesWithPhases(IEnumerable<AppointmentTimelineDto> items)
    {
        var all = items.ToList();

        // (1) Ứng viên lồng: B nằm gọn trong pha Ủ của một host, không đụng active ca khác.
        var hostOf = new Dictionary<Guid, AppointmentTimelineDto>();
        foreach (var b in all)
        {
            var host = FindWaitingHost(b.StartTime, b.EndTime, all, b.AppointmentId);
            if (host is not null && !CollidesActive(b, all, host))
                hostOf[b.AppointmentId] = host;
        }

        var nestedIds = hostOf.Keys.ToHashSet();

        // (2) Xương sống: CASCADE cho mọi ca KHÔNG lồng (thay lane-split "chia đôi cột" cũ).
        var backbone = all.Where(a => !nestedIds.Contains(a.AppointmentId));
        var positioned = PackCascade(backbone).ToDictionary(p => p.Dto.AppointmentId);
        var result = positioned.Values.ToList();

        // (3) Ca lồng: gom theo host, sắp theo start, xếp CHỒNG trong lòng host (kế thừa geometry host).
        foreach (var group in hostOf.GroupBy(kv => kv.Value.AppointmentId))
        {
            var host = group.First().Value;
            // Host phải nằm trong backbone; nếu chính host cũng bị coi là lồng (hi hữu, chuỗi lồng) -> bỏ qua.
            if (!positioned.TryGetValue(host.AppointmentId, out var hostPos)) continue;

            var nestedDtos = group
                .Select(kv => all.First(a => a.AppointmentId == kv.Key))
                .OrderBy(a => a.StartTime).ThenBy(a => a.EndTime)
                .ToList();

            foreach (var cluster in ClusterByOverlap(nestedDtos))
                EmitCascade(result, cluster, (dto, _) =>
                    hostPos with { Dto = dto, IsNested = true, HostId = host.AppointmentId, CascadeIndex = 0, OverflowItems = null });
        }

        return result;
    }

    /// <summary>
    /// Tìm host mà khoảng [start,end) LỒNG GỌN vào pha Ủ (Warten) của nó:
    /// host có gap ủ thật (WaitingEnd > ServiceEnd) và [start,end) ⊆ [host.ServiceEnd, host.WaitingEnd].
    /// null = không lồng được. Dùng CHUNG cho khối thật (<see cref="PackLanesWithPhases"/>) và bóng ma
    /// kéo-thả -> luật lồng ĐỒNG BỘ. Xét WaitingEnd>ServiceEnd (gap thật) thay vì cờ IsMultiPhase
    /// (cờ gộp cả styling -> ca chỉ-styling-không-ủ sẽ không có chỗ lồng).
    /// </summary>
    public static AppointmentTimelineDto? FindWaitingHost(
        DateTimeOffset start, DateTimeOffset end,
        IEnumerable<AppointmentTimelineDto> items, Guid? excludeId = null)
        => items.FirstOrDefault(a =>
            (excludeId is null || a.AppointmentId != excludeId.Value) &&
            a.WaitingEnd > a.ServiceEnd && start >= a.ServiceEnd && end <= a.WaitingEnd);

    /// <summary>Các đoạn thợ thực sự BẬN: pha Service, và pha Styling nếu có
    /// (pha Ủ [ServiceEnd,WaitingEnd] KHÔNG tính — mirror BookingEngine.BuildTimelines).</summary>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> ActiveSegments(
        DateTimeOffset start, DateTimeOffset serviceEnd, DateTimeOffset waitingEnd, DateTimeOffset end)
    {
        var segs = new List<(DateTimeOffset, DateTimeOffset)>(2) { (start, serviceEnd) };
        if (end > waitingEnd) segs.Add((waitingEnd, end));
        return segs;
    }

    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> ActiveSegments(AppointmentTimelineDto a)
        => ActiveSegments(a.StartTime, a.ServiceEnd, a.WaitingEnd, a.EndTime);

    /// <summary>Hai tập đoạn active có giao nhau không (interval-overlap từng cặp).</summary>
    public static bool ActiveSegmentsCollide(
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> a,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> b)
    {
        foreach (var s1 in a)
        foreach (var s2 in b)
            if (s1.Start < s2.End && s2.Start < s1.End) return true;
        return false;
    }

    /// <summary>B có đụng pha ACTIVE của bất kỳ ca nào khác (ngoài host đang xét) cùng cột không?
    /// Có -> KHÔNG cho lồng, để B ở backbone và lộ đúng cảnh báo trùng thợ.</summary>
    private static bool CollidesActive(
        AppointmentTimelineDto b, IReadOnlyList<AppointmentTimelineDto> all, AppointmentTimelineDto host)
    {
        var bActive = ActiveSegments(b);
        foreach (var other in all)
        {
            if (other.AppointmentId == b.AppointmentId || other.AppointmentId == host.AppointmentId) continue;
            if (ActiveSegmentsCollide(bActive, ActiveSegments(other))) return true;
        }
        return false;
    }
}

/// <summary>Một ca đã được tính sẵn vị trí để render trong cột thợ.
/// IsNested/HostId (Ticket 04A): ca "lồng" vào pha Ủ của host -> render thụt lề + z cao.
/// CascadeIndex: lớp xếp chồng trong cụm trùng giờ (0 = đáy, 1 = thẻ đè lên) -> offset dọc + z ở lớp view.
/// OverflowItems: các ca bị ẩn khỏi cascade (từ ca thứ 3) mà thẻ này đại diện -> badge "+N" mở popover.</summary>
public record PositionedAppointment(
    AppointmentTimelineDto Dto, int Lane, int LaneCount, bool IsNested = false, Guid? HostId = null,
    int CascadeIndex = 0, IReadOnlyList<AppointmentTimelineDto>? OverflowItems = null);

/// <summary>Một cột dọc của Timeline = 1 người thợ + toàn bộ ca của thợ đó trong ngày.</summary>
public record StaffColumn(Guid StaffId, string Name, string Title, IReadOnlyList<AppointmentTimelineDto> Items);
