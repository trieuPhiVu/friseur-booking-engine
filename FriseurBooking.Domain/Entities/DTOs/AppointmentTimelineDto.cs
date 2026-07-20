namespace FriseurBooking.Domain.Entities.DTOs;

/// <summary>
/// DTO phẳng (flat) đổ trực tiếp lên UI Live Scheduler.
/// Gom trọn thông tin của 1 lịch hẹn sau khi INNER JOIN 4 bảng
/// (appointments + staffs + customers + services) để Dapper map 1 phát,
/// tránh N+1 query khi vẽ Timeline theo cột nhân viên.
/// </summary>
public record AppointmentTimelineDto
{
    // --- Định danh lịch hẹn ---
    public Guid AppointmentId { get; init; }

    // Mã tra cứu hiển thị cho khách/lễ tân (ánh xạ từ cột token)
    public string BookingRef { get; init; } = null!;

    // --- Thông tin thợ (cột dọc của Timeline) ---
    public Guid StaffId { get; init; }
    public string StaffName { get; init; } = null!;

    // Chức danh thợ (VD: Meister, Stylist). Chưa có cột trong DB -> sẽ xử lý ở tầng Repo.
    public string StaffTitle { get; init; } = null!;

    // --- Các mốc thời gian 3-Phase (giờ Berlin, đã bọc Timezone) ---
    public DateTimeOffset StartTime { get; init; }   // Bắt đầu pha Service (làm chủ động)
    public DateTimeOffset ServiceEnd { get; init; }  // Kết thúc pha Service -> vào pha Waiting
    public DateTimeOffset WaitingEnd { get; init; }  // Kết thúc pha Waiting (ngấm thuốc) -> vào pha Styling
    public DateTimeOffset EndTime { get; init; }     // Kết thúc toàn bộ lịch hẹn

    // --- Trạng thái & nguồn đặt ---
    public string Status { get; init; } = null!;     // Confirmed | Done | Cancelled | NoShow
    public bool IsWalkIn { get; init; }              // Khách vãng lai đi vào không hẹn trước

    // Nguồn đặt lịch (Online, Phone, WalkIn...). Chưa có cột trong DB -> sẽ xử lý ở tầng Repo.
    public string BookingSource { get; init; } = null!;

    // Giá chốt tại thời điểm đặt (giữ nguyên kiểu string như cột priceatbooking)
    public string PriceAtBooking { get; init; } = null!;

    // --- Thông tin khách hàng ---
    public Guid CustomerId { get; init; }
    public string CustomerName { get; init; } = null!;   // Tên đầy đủ (chỉ dùng cho popup chi tiết của lễ tân)

    // GDPR: tên đã ẩn danh sẵn ở tầng Repo để màn hình tiệm/iPad công cộng không lộ danh tính khách.
    // Vẽ trực tiếp trên khối lịch (@Appt.MaskedCustomerName), KHÔNG tính lại mỗi lần re-render.
    public string MaskedCustomerName { get; init; } = null!;

    public string CustomerPhone { get; init; } = null!;
    public int NoShowCount { get; init; }                // Số lần bùng lịch -> cảnh báo lễ tân

    // --- Thông tin dịch vụ ---
    public string ServiceName { get; init; } = null!;
    public int TotalDurationMinutes { get; init; }       // serviceminutes + waitingminutes + stylingminutes (KHÔNG gồm buffer)

    // True nếu lịch có pha chờ/tạo kiểu (waiting/styling > 0) -> UI vẽ khối gãy 3 đoạn
    public bool IsMultiPhase { get; init; }

    // --- Tín hiệu LANE-TYPE: điều khiển cơ chế gối đầu & tô màu lane ---
    public bool IsChemical { get; init; }   // Ca hóa chất -> lane hóa chất (cap song song = 2)
    public bool IsCutting { get; init; }     // Ca cắt tóc -> chỉ Anh Chủ làm (cap song song = 1)

    // Trần số lịch được phép chồng (gối đầu) trong cùng 1 lane tại 1 thời điểm.
    // Ánh xạ từ services.maxparallelslots -> UI vẽ đúng số slot Sảnh chờ.
    public int MaxParallelSlots { get; init; }

    /// <summary>
    /// Ẩn danh tên khách theo chuẩn GDPR: "Alex Müller" -> "Alex M.".
    /// Chuỗi rỗng -> "Gast" (khách vãng lai). Gọi 1 lần lúc map DTO ở Repo.
    /// </summary>
    public static string MaskName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "Gast";

        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 1 ? parts[0] : $"{parts[0]} {char.ToUpper(parts[^1][0])}.";
    }
}
