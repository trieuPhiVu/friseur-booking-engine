namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// (Ticket 08) Phân loại hành động của một dòng nhật ký — quyết định MÀU viền trái + tông avatar:
///  • <see cref="Created"/>    → Emerald (ca mới / booking online mới về).
///  • <see cref="Done"/>       → Emerald (đóng ca "Fertig" — hoàn tất tích cực). (Ticket 11B)
///  • <see cref="Rescheduled"/> → Amber   (đổi giờ / chuyển thợ — kéo-thả).
///  • <see cref="Cancelled"/>   → Rose    (hủy ca / Storno).
///  • <see cref="NoShow"/>     → Rose    (đánh dấu khách không đến). (Ticket 11B)
/// </summary>
public enum ActivityCategory
{
    Created,
    Rescheduled,
    Cancelled,
    Done,
    NoShow
}

/// <summary>
/// (Ticket 08) Một dòng trong dòng chảy "Aktivitäten" (Action-Log kiểu Slack) ở đáy Cột Phải (State A).
/// Rich-text tách 3 mảnh <see cref="ActionPrefix"/> · <see cref="Customer"/> · <see cref="ActionSuffix"/>
/// để tên khách nổi lên giữa câu hành động xám; <see cref="Badges"/> là các pill mono (giờ mới / thợ đổi).
/// record -> bằng-giá-trị, hợp với danh sách bất biến + cờ <see cref="IsNew"/> để bật flash lần đẩy mới.
/// v1 là MOCK feed (chưa có bảng audit trong DB) — nuôi UI mượt trước, nối persistence ở ticket sau.
/// </summary>
public sealed record ActivityLogEntry(
    Guid Id,
    string Actor,              // Người thao tác ("Empfang", "Anh Hưng"...). Bỏ qua khi IsBot.
    bool IsBot,                // true = Online-Buchung tự động -> avatar ⚡ thay vì chữ cái đầu.
    ActivityCategory Category,
    string ActionPrefix,       // Vế trước tên khách, VD "hat den Termin von".
    string Customer,           // Tên khách (đã ẩn danh GDPR) nổi giữa câu.
    string ActionSuffix,       // Vế sau tên khách, VD "verschoben".
    IReadOnlyList<string> Badges,
    DateTimeOffset Timestamp,
    bool IsNew = false);       // Vừa đẩy vào -> component gắn animate-fade-in (flash amber rồi tắt).

/// <summary>
/// (Ticket 08) Gom màu/nhãn của Action-Log về MỘT chỗ (mirror lối <see cref="SchedulerVisuals"/>).
/// Chuỗi Tailwind là LITERAL đầy đủ để bộ dò nội dung của Tailwind v4 quét được (không nội suy runtime).
/// </summary>
public static class ActivityVisuals
{
    /// <summary>Màu viền trái (border-l-2) phân loại hành động.</summary>
    public static string BorderClass(ActivityCategory c) => c switch
    {
        ActivityCategory.Created => "border-l-emerald-400",
        ActivityCategory.Done => "border-l-emerald-400",
        ActivityCategory.Rescheduled => "border-l-amber-400",
        _ => "border-l-rose-400"   // Cancelled + NoShow
    };

    /// <summary>Nền + chữ của avatar tròn 24px, ăn tông với viền trái.</summary>
    public static (string Bg, string Ink) AvatarSkin(ActivityCategory c) => c switch
    {
        ActivityCategory.Created => ("bg-emerald-50", "text-emerald-600"),
        ActivityCategory.Done => ("bg-emerald-50", "text-emerald-600"),
        ActivityCategory.Rescheduled => ("bg-amber-50", "text-amber-600"),
        _ => ("bg-rose-50", "text-rose-600")   // Cancelled + NoShow
    };

    /// <summary>Chữ cái đầu tên người thao tác cho avatar ("Empfang" -> "E"; rỗng -> "•").</summary>
    public static string Initial(string? actor)
        => string.IsNullOrWhiteSpace(actor) ? "•" : char.ToUpperInvariant(actor.Trim()[0]).ToString();
}

/// <summary>
/// (Ticket 08) Dữ liệu mẫu cho Action-Log — vẽ sẵn vài dòng (tạo ca / kéo-thả đổi giờ / hủy / No-Show /
/// booking online) để dòng chảy hoạt động hiện mượt ngay khi mở màn, trước khi có sự kiện thật.
/// Nhận mốc "bây giờ" (giờ Berlin) từ Coordinator -> mọi dòng lùi vài phút để đọc như vừa xảy ra.
/// </summary>
public static class ActivityLogMock
{
    public static IReadOnlyList<ActivityLogEntry> Seed(DateTimeOffset now) =>
    [
        new(Guid.NewGuid(), "Empfang", false, ActivityCategory.Rescheduled,
            "hat den Termin von", "Sabine K.", "verschoben",
            ["14:30–15:15", "→ Anh Hưng"], now.AddMinutes(-2)),

        new(Guid.NewGuid(), "", true, ActivityCategory.Created,
            "Neue Online-Buchung von", "Thomas B.", "eingegangen",
            ["16:00–16:30", "Herrenschnitt"], now.AddMinutes(-9)),

        new(Guid.NewGuid(), "Anh Hưng", false, ActivityCategory.Created,
            "hat einen Termin für", "Laura M.", "angelegt",
            ["11:00–12:30", "Färben"], now.AddMinutes(-24)),

        new(Guid.NewGuid(), "Empfang", false, ActivityCategory.Cancelled,
            "hat den Termin von", "Kevin S.", "storniert",
            ["10:30–11:00"], now.AddMinutes(-41)),

        new(Guid.NewGuid(), "Anh Hưng", false, ActivityCategory.Cancelled,
            "hat", "Julia R.", "als No-Show markiert",
            ["09:00–09:45"], now.AddMinutes(-58)),
    ];
}
