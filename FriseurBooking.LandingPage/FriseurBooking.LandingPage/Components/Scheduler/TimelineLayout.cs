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

    /// <summary>
    /// Xếp lane cho các ca TRONG CÙNG 1 cột thợ theo từng CỤM TRÙNG GIỜ (overlap cluster):
    ///  - Gom các ca trùng nhau (liên thông) thành 1 cụm; LaneCount = mức chồng của riêng cụm đó.
    ///  - Ca nào đứng một mình một khung giờ -> cụm chỉ có nó -> LaneCount = 1 (chiếm trọn 100% bề ngang cột).
    /// Nhờ vậy 2 ca chồng đầu buổi sáng chia đôi cột, nhưng ca lẻ buổi chiều vẫn full bề ngang.
    /// </summary>
    public static IReadOnlyList<PositionedAppointment> PackLanes(IEnumerable<AppointmentTimelineDto> items)
    {
        var ordered = items.OrderBy(a => a.StartTime).ThenBy(a => a.EndTime).ToList();
        var result = new List<PositionedAppointment>(ordered.Count);

        // Đệm gom ca của cụm hiện tại (kèm lane đã gán) + mốc kết thúc muộn nhất của cụm
        var clusterItems = new List<(AppointmentTimelineDto Dto, int Lane)>();
        var laneEndTimes = new List<DateTimeOffset>();
        var clusterMaxEnd = DateTimeOffset.MinValue;

        // Chốt sổ cụm: biết được LaneCount cục bộ rồi mới phát cho từng ca trong cụm
        void FlushCluster()
        {
            var laneCount = Math.Max(1, laneEndTimes.Count);
            foreach (var (dto, lane) in clusterItems)
            {
                result.Add(new PositionedAppointment(dto, lane, laneCount));
            }

            clusterItems.Clear();
            laneEndTimes.Clear();
            clusterMaxEnd = DateTimeOffset.MinValue;
        }

        foreach (var appointment in ordered)
        {
            // Ca này không chạm cụm đang mở (bắt đầu >= mốc kết thúc muộn nhất của cụm) -> chốt cụm cũ, mở cụm mới
            if (clusterItems.Count > 0 && appointment.StartTime >= clusterMaxEnd)
            {
                FlushCluster();
            }

            // Tìm lane rảnh trong cụm hiện tại; hết lane thì mở thêm lane mới
            var lane = -1;
            for (var i = 0; i < laneEndTimes.Count; i++)
            {
                if (laneEndTimes[i] <= appointment.StartTime)
                {
                    lane = i;
                    laneEndTimes[i] = appointment.EndTime;
                    break;
                }
            }

            if (lane == -1)
            {
                lane = laneEndTimes.Count;
                laneEndTimes.Add(appointment.EndTime);
            }

            clusterItems.Add((appointment, lane));
            if (appointment.EndTime > clusterMaxEnd) clusterMaxEnd = appointment.EndTime;
        }

        FlushCluster(); // chốt nốt cụm cuối cùng
        return result;
    }
}

/// <summary>Một ca đã được tính sẵn vị trí lane để render trong cột thợ.</summary>
public record PositionedAppointment(AppointmentTimelineDto Dto, int Lane, int LaneCount);

/// <summary>Một cột dọc của Timeline = 1 người thợ + toàn bộ ca của thợ đó trong ngày.</summary>
public record StaffColumn(Guid StaffId, string Name, string Title, IReadOnlyList<AppointmentTimelineDto> Items);
