using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Gom quy tắc tô màu/nhãn của Timeline về một chỗ để razor gọn (bám bảng màu hệ thống:
/// #2D362E xanh rêu, #C97A63 terracotta, #FDFBF7 kem).
/// </summary>
public static class SchedulerVisuals
{
    /// <summary>Màu khối ca theo LANE-TYPE: cắt (Anh Chủ) xanh rêu, hóa chất terracotta, còn lại trung tính.</summary>
    public static string BlockAccent(AppointmentTimelineDto a)
    {
        if (a.IsCutting) return "bg-[#2D362E] text-[#FDFBF7] border-[#232A24]";
        if (a.IsChemical) return "bg-[#C97A63] text-[#FDFBF7] border-[#B4674F]";
        return "bg-[#EFE9DE] text-[#2D362E] border-[#D8CFBE]";
    }

    /// <summary>Trạng thái -> (nhãn tiếng Đức, class badge).</summary>
    public static (string Label, string Class) StatusBadge(string status) => status switch
    {
        "Confirmed" => ("Bestätigt", "bg-emerald-100 text-emerald-800"),
        "Done" => ("Erledigt", "bg-stone-200 text-stone-600"),
        "NoShow" => ("Nicht erschienen", "bg-red-100 text-red-700"),
        "Cancelled" => ("Storniert", "bg-stone-200 text-stone-500 line-through"),
        _ => (status, "bg-stone-100 text-stone-600")
    };

    /// <summary>Nguồn đặt -> (nhãn, class badge màu) cho badge nhỏ trên khối.</summary>
    public static (string Label, string Class) SourceBadge(string source) => source switch
    {
        "Online" => ("Online", "bg-sky-100 text-sky-700"),
        "Phone" => ("Telefon", "bg-violet-100 text-violet-700"),
        "WalkIn" => ("Walk-in", "bg-amber-100 text-amber-800"),
        "Internal" => ("Intern", "bg-stone-200 text-stone-700"),
        _ => (source, "bg-stone-100 text-stone-600")
    };

    /// <summary>Ca đã xong/bùng thì làm mờ bớt cho lễ tân dễ phân biệt với ca đang hoạt động.</summary>
    public static string StatusDim(string status) => status is "Done" or "NoShow" ? "opacity-60" : "";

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
        ValidationReason.CuttingLaneFull => "Schneidestuhl belegt",      // Kẹt ghế cắt
        ValidationReason.ChemicalLaneFull => "Färben ausgelastet",       // Quá tải nhuộm/hóa chất
        ValidationReason.StaffPoolFull => "Kein Föhn-Platz frei",        // Quá tải ca sấy — hết thợ rảnh
        ValidationReason.CustomerDoubleBooked => "Kunde doppelt gebucht",// Trùng lịch khách
        ValidationReason.StaffColumnBusy => "Platz belegt",              // Ô trên cột thợ này đã có ca (client-only)
        // Các luật mềm (chỉ khách online mới vấp) — Admin đã thả lỏng nên hầu như không hiện ở đây:
        ValidationReason.GoldenHourViolation => "Ungünstige Zeit",       // Ngoài khung giờ vàng
        ValidationReason.CreatesDeadGap => "Lücke entsteht",             // Tạo khoảng chết 30'
        ValidationReason.FarFutureBigGap => "Zu früh platziert",         // Nhảy vào giữa khoảng trống xa
        _ => ""                                                          // Valid -> không nhãn
    };
}