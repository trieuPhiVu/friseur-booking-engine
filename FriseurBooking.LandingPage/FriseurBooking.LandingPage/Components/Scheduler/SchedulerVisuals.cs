using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Gom quy tắc tô màu/nhãn của Timeline về MỘT chỗ (nguồn chân lý duy nhất) để razor gọn.
/// (Ticket 06 — Color Restraint System) Bám Bộ Quy Chuẩn Thiết Kế slate/white:
///  • Loại dịch vụ -> accent-border trái 4px (<see cref="ServiceAccent"/>): Cắt=blue, Hóa chất=purple, Dưỡng=teal.
///  • Trạng thái + trục thời gian -> nền/viền thẻ (<see cref="SurfaceClass"/>): Done/NoShow chìm, live=ring xanh, lố giờ=xám chìm.
/// Mọi chuỗi Tailwind là LITERAL đầy đủ (không nội suy runtime) để @source purge quét được.
/// </summary>
public static class SchedulerVisuals
{
    /// <summary>
    /// (Pastel Refactor) MÀU NỀN cho vạch Accent Bar dọc bo tròn ở lề trái — phân loại dịch vụ, độc lập
    /// trạng thái thẻ. Đổi từ tông đậm chói (-600) sang PASTEL sắc nét vừa (-400/-500) để dịu mắt mà vẫn
    /// phân biệt rõ trên nền trắng: Cắt/Tạo kiểu = sky-400, Hóa chất (nhuộm/tẩy) = purple-400,
    /// Dưỡng/Gội/Sấy = emerald-400 (emerald-400 tươi hơn Done xám nên không lẫn). Trả CHỈ class bg để
    /// razor bơm vào thanh &lt;span&gt; absolute (không còn dùng border-l).
    /// </summary>
    public static string ServiceAccent(AppointmentTimelineDto a)
    {
        if (a.IsCutting) return "bg-sky-400";
        if (a.IsChemical) return "bg-purple-400";
        return "bg-emerald-400";
    }

    /// <summary>
    /// (Ticket 10D) Accent-bar cho chip PRESET walk-in — soi gương <see cref="ServiceAccent"/> nhưng nhận
    /// cờ năng lực trực tiếp (chip chưa là ca thật): Cắt/Tạo kiểu = sky-400, Hóa chất = purple-400,
    /// Dưỡng/Gội/Sấy = emerald-400.
    /// </summary>
    public static string PresetAccent(bool isCutting, bool isChemical)
    {
        if (isCutting) return "bg-sky-400";
        if (isChemical) return "bg-purple-400";
        return "bg-emerald-400";
    }

    /// <summary>
    /// (Ticket 10D) 3 nhánh banner LIVE của Quick Walk-in Popover, map thẳng từ <see cref="WalkinFit"/>:
    ///  • 🟢 Ok           -> emerald, "Passt — {N}m frei" (còn N phút trống trước pha active kế / giờ đóng cửa).
    ///  • 🟡 Nested       -> amber,   "Wird eingeschoben (Einwirkzeit)" (lồng gọn pha Ủ ca cũ -> render Eingeschoben).
    ///  • 🔴 DoubleBooked -> rose,    "⚠ Überschneidet aktive Phase (+{x}m)" (đè pha active -> vẫn ghi, cờ trùng lịch Q1).
    /// Trả (chữ banner, class khối banner, class chấm màu) — chuỗi Tailwind LITERAL để bộ dò purge quét được.
    /// </summary>
    public static (string Text, string ContainerClass, string DotClass) WalkinBannerInfo(WalkinFit fit) => fit.Banner switch
    {
        WalkinBanner.DoubleBooked => (
            $"Überschneidet aktive Phase (+{fit.OverflowMinutes}m)",
            "bg-rose-50 border border-rose-300 text-rose-700",
            "bg-rose-500"),
        WalkinBanner.Nested => (
            "Wird eingeschoben (Einwirkzeit)",
            "bg-amber-50 border border-amber-300 text-amber-800",
            "bg-amber-500"),
        _ => (
            $"Passt — {fit.MaxActiveMinutes}m frei",
            "bg-emerald-50 border border-emerald-300 text-emerald-800",
            "bg-emerald-500"),
    };

    /// <summary>
    /// (Spec Customer Info) Màu CHỮ cho avatar viết-tắt (KHÔNG nền tròn) — suy TỪ tên đã ẩn danh qua
    /// hash ổn định để mỗi khách một tông cố định giữa các lần render. Palette bám spec
    /// (blue/fuchsia/emerald/amber/rose-600); rỗng -> slate-500 trung tính.
    /// </summary>
    public static string AvatarColor(string? maskedName)
    {
        if (string.IsNullOrWhiteSpace(maskedName)) return "text-slate-500";
        var h = 0;
        foreach (var c in maskedName) h = (h * 31 + c) & 0x7fffffff;   // hash ổn định, không dựa random
        return AvatarInk[h % AvatarInk.Length];
    }

    private static readonly string[] AvatarInk =
    {
        "text-blue-600", "text-fuchsia-600", "text-emerald-600", "text-amber-600", "text-rose-600",
    };

    /// <summary>
    /// (Spec Source Badge) Nhãn nguồn đặt tiếng Đức cho pill xám ở góc phải card lưới. Pill dùng CHUNG
    /// một tông slate (không màu theo nguồn) -> chỉ cần chuỗi nhãn ở đây.
    /// </summary>
    public static string SourceLabel(string source) => source switch
    {
        "Online" => "Online",
        "App" => "App",
        "Phone" => "Telefon",
        "WalkIn" => "Walk-in",
        "Internal" => "Intern",
        _ => "Direkt"
    };

    /// <summary>
    /// (Ticket 06) Nền + viền thẻ ca theo TRẠNG THÁI trước, TRỤC THỜI GIAN sau. Thay hẳn mô hình cũ
    /// "nhuộm đen cả thẻ khi live". Ưu tiên:
    ///  1. NoShow  -> hồng chìm (đã bùng).
    ///  2. Done    -> xám chìm (đã xong).
    ///  3. Confirmed &amp; đã quá EndTime -> XÁM CHÌM như Done (bỏ viền đỏ chói gây nhiễu): ca lố giờ chỉ
    ///     cần lùi xuống nền, KHÔNG hò hét. Giữ opacity-70 (đậm hơn Done opacity-60 một nhịp) + KHÔNG có
    ///     chip "✓ Fertig" -> vẫn phân biệt "quá giờ nhưng CHƯA chốt" với ca đã Done.
    ///  4. Confirmed &amp; đang trong khung giờ -> nền xanh RẤT nhạt + viền xanh mềm (đang diễn ra) — thay
    ///     ring-2 chói cũ để dịu mắt & không chọi Accent Bar lề trái (nhận biết chính vẫn qua now-line).
    ///  5. Còn lại (sắp tới / Cancelled v1) -> nền trắng mặc định.
    /// </summary>
    public static string SurfaceClass(AppointmentTimelineDto a, DateTimeOffset now) => a.Status switch
    {
        "NoShow" => "bg-rose-50/80 border border-rose-300 opacity-70",
        "Done" => "bg-slate-50/80 border border-slate-200 opacity-60",
        _ when now > a.EndTime && a.Status == "Confirmed"
            => "bg-slate-50/80 border border-slate-200 opacity-70",
        _ when now >= a.StartTime && now <= a.EndTime && a.Status == "Confirmed"
            => "bg-blue-50/50 border border-blue-300",
        _ => "bg-white border border-slate-200/80"
    };

    /// <summary>
    /// (Ticket 06) Chip góc trạng thái trên khối lưới: chỉ hiện cho ca ĐÃ chốt số phận
    /// (Done/NoShow). Confirmed/Cancelled trả null -> không vẽ chip. (icon+nhãn, class chip).
    /// </summary>
    public static (string Label, string Class)? StatusChip(string status) => status switch
    {
        "Done" => ("✓ Fertig", "bg-slate-100 text-slate-800"),
        "NoShow" => ("🚫 No-Show", "bg-rose-100/80 text-rose-800"),
        _ => null
    };

    /// <summary>Trạng thái -> (nhãn tiếng Đức, class badge) cho popup chi tiết (palette slate).</summary>
    public static (string Label, string Class) StatusBadge(string status) => status switch
    {
        "Confirmed" => ("Bestätigt", "bg-emerald-100/80 text-emerald-800"),
        "Done" => ("Erledigt", "bg-slate-100 text-slate-800"),
        "NoShow" => ("Nicht erschienen", "bg-rose-100/80 text-rose-800"),
        "Cancelled" => ("Storniert", "bg-slate-100 text-slate-500 line-through"),
        _ => (status, "bg-slate-100 text-slate-600")
    };

    /// <summary>
    /// (Ticket 06H) Icon nguồn CÔ ĐỌNG cho cụm góc phải card lưới: Online = 🌐, còn lại
    /// (Phone/WalkIn/Internal = đặt trực tiếp tại tiệm) = 📞. Trả kèm Title tiếng Đức làm tooltip/aria.
    /// Chỉ vẽ cho card Confirmed — card Done/NoShow nhường góc cho chip số phận (<see cref="StatusChip"/>).
    /// </summary>
    public static (string Icon, string Title) SourceGridIcon(string source) => source switch
    {
        "Online" => ("🌐", "Online-Buchung"),
        _ => ("📞", "Direkt")
    };

    /// <summary>
    /// (Ticket 06H) Chữ viết tắt cho avatar tròn trên card lưới, suy TỪ tên ĐÃ ẩn danh
    /// (<c>MaskedCustomerName</c>) — KHÔNG chạm tên đầy đủ, giữ GDPR trên màn công cộng.
    /// "Alex M." -> "AM"; "Gast" -> "G"; rỗng -> "?".
    /// </summary>
    public static string Initials(string? maskedName)
    {
        if (string.IsNullOrWhiteSpace(maskedName)) return "?";
        var parts = maskedName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = char.ToUpperInvariant(parts[0][0]);
        return parts.Length == 1 ? first.ToString() : $"{first}{char.ToUpperInvariant(parts[^1][0])}";
    }

    /// <summary>Nguồn đặt -> (nhãn, class badge màu) cho badge nhỏ trên khối.</summary>
    public static (string Label, string Class) SourceBadge(string source) => source switch
    {
        "Online" => ("Online", "bg-sky-100/80 text-sky-800"),
        "Phone" => ("Telefon", "bg-violet-100/80 text-violet-800"),
        "WalkIn" => ("Walk-in", "bg-amber-100/80 text-amber-800"),
        "Internal" => ("Intern", "bg-slate-100 text-slate-700"),
        _ => (source, "bg-slate-100 text-slate-600")
    };

    // ==========================================================
    // (Ticket 08 · Capacity Meter kiểu Jira WIP-Limit) — công suất LÀM VIỆC của từng cột thợ trong ngày.
    // ==========================================================

    /// <summary>Tổng phút làm việc/ngày của MỘT thợ (mẫu số): số block × 30'. Bám SalonConfigConstants.</summary>
    private const double StaffWorkingMinutes = SalonConfigConstants.TotalBlocksInDay * 30;

    /// <summary>Ngưỡng "Lane-Full": vượt mức này header cột ngả amber + badge "Voll" (mirror WIP-Limit Jira).</summary>
    public const int LaneFullThreshold = 80;

    /// <summary>
    /// % công suất LÀM VIỆC của 1 thợ trong ngày = thời gian THỢ BẬN / tổng phút làm việc. "Bận" chỉ tính
    /// pha Service + Styling (pha Ủ thợ RẢNH nên KHÔNG tính) — ĐỒNG BỘ công thức Auslastung ở TagesOverview.
    /// Chỉ đếm ca còn chiếm chỗ (Confirmed/Done); NoShow đã trả chỗ, Cancelled đã ẩn -> loại. Clamp 0..100.
    /// </summary>
    public static int LaneCapacityPct(IEnumerable<AppointmentTimelineDto> items)
    {
        double busy = 0;
        foreach (var a in items)
        {
            if (a.Status is not ("Confirmed" or "Done")) continue;
            busy += (a.ServiceEnd - a.StartTime).TotalMinutes   // pha làm chủ động
                  + (a.EndTime - a.WaitingEnd).TotalMinutes;    // pha tạo kiểu (0 nếu ca 1-pha)
        }
        return (int)Math.Round(Math.Clamp(busy / StaffWorkingMinutes * 100, 0, 100));
    }

    /// <summary>Cột thợ đã "đầy" chưa (&gt; <see cref="LaneFullThreshold"/>%).</summary>
    public static bool IsLaneFull(int pct) => pct > LaneFullThreshold;

    /// <summary>
    /// Nền + viền header cột thợ theo tải: đầy (&gt;80%) -> amber mỏng (bg-amber-50/60 + border-amber-200);
    /// còn lại -> rỗng (giữ nguyên nền trắng/viền slate gốc của hàng tiêu đề).
    /// </summary>
    public static string LaneHeaderClass(int pct) =>
        IsLaneFull(pct) ? "bg-amber-50/60 border-amber-200" : "";

    /// <summary>
    /// Màu thanh progress 2px dưới tên thợ, chuyển mượt theo tải: &lt;50% emerald (thoáng) -> 50–80% sky
    /// (đang lấp) -> &gt;80% amber (sắp đầy). Trả CHỈ class bg để razor bơm vào thanh fill.
    /// </summary>
    public static string LaneBarColor(int pct) => pct switch
    {
        > LaneFullThreshold => "bg-amber-500",
        >= 50 => "bg-sky-500",
        _ => "bg-emerald-500"
    };

    /// <summary>Ca đã xong/bùng thì làm mờ bớt cho lễ tân dễ phân biệt với ca đang hoạt động.
    /// (Dùng cho Sảnh chờ <c>SchedulerInboxCard</c>; trên lưới đã gộp vào <see cref="SurfaceClass"/>.)</summary>
    public static string StatusDim(string status) => status is "Done" or "NoShow" ? "opacity-60" : "";

    /// <summary>
    /// (Ticket 07A) Badge trạng thái kênh SignalR trên Board Toolbar — chấm màu + nhãn Đức để lễ tân
    /// biết lưới còn nhận cập nhật tức thời hay đã rớt (phải bấm ⟳ tự làm mới): Live (xanh),
    /// Verbinde… (hổ phách, đang nối lại), Getrennt (đỏ, mất kết nối). Trả (nhãn, class chấm, class chữ).
    /// </summary>
    public static (string Label, string DotClass, string TextClass) ConnectionBadge(SignalRConnectionState state) => state switch
    {
        SignalRConnectionState.Live => ("Live", "bg-emerald-500", "text-slate-500"),
        SignalRConnectionState.Reconnecting => ("Verbinde…", "bg-amber-500 animate-pulse", "text-amber-700"),
        _ => ("Getrennt", "bg-rose-500", "text-rose-700"),
    };

    /// <summary>
    /// (Ticket 03D) Lý do bóng ma ĐỎ -> nhãn NGẮN tiếng Đức bơm thẳng lên lưới, khớp NGHĨA với
    /// <c>ErrorInfo.Description</c> mà Server trả khi snap-back (<see cref="AppointmentErrors.FromReason"/>)
    /// -> tooltip trên lưới == toast báo lỗi, lễ tân đọc một mạch cùng lý do dù chặn ở client hay server.
    /// Chuỗi rút gọn (không chấm câu) để lọt khối 30' hẹp; comment Việt giữ nguyên quy ước dự án.
    /// <see cref="ValidationReason.Valid"/> trả rỗng (bóng xanh không cần nhãn).
    /// </summary>
    public static string ReasonLabel(ValidationReason reason) => reason switch
    {
        ValidationReason.PastCutoff => "Vergangenheit",                  // Giờ đã trôi qua
        ValidationReason.AfterClosingTime => "Nach Öffnungszeit",        // Quá giờ đóng cửa
        ValidationReason.NoCapableStaffFree => "Kein Mitarbeiter frei",  // Không còn thợ hợp vai rảnh
        ValidationReason.StaffNotCapable => "Falscher Mitarbeiter",       // Thợ này không đảm nhận dịch vụ này
        ValidationReason.CustomerDoubleBooked => "Kunde doppelt gebucht",// Trùng lịch khách
        ValidationReason.StaffColumnBusy => "Platz belegt",              // Thân thợ này đã kẹt ca khác
        // Các luật mềm (chỉ khách online mới vấp) — Admin đã thả lỏng nên hầu như không hiện ở đây:
        ValidationReason.GoldenHourViolation => "Ungünstige Zeit",       // Ngoài khung giờ vàng
        ValidationReason.CreatesDeadGap => "Lücke entsteht",             // Tạo khoảng chết 30'
        ValidationReason.FarFutureBigGap => "Zu früh platziert",         // Nhảy vào giữa khoảng trống xa
        _ => ""                                                          // Valid -> không nhãn
    };
}

/// <summary>
/// (Ticket 07A) Trạng thái kênh SignalR của Live-Scheduler, do <c>SchedulerPage</c> suy từ vòng đời
/// <c>HubConnection</c> (Reconnecting/Reconnected/Closed + kết quả StartAsync) và bơm xuống Board Toolbar.
/// </summary>
public enum SignalRConnectionState
{
    Live,           // Kết nối tốt, lưới nhận cập nhật tức thời
    Reconnecting,   // Đang nối lại (mạng chớp) — tạm mất realtime
    Disconnected    // Mất hẳn kết nối — lễ tân phải bấm ⟳ tự làm mới
}