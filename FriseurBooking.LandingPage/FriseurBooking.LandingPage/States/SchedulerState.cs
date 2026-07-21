using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Services;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.LandingPage.States;

/// <summary>
/// HÒM THƯ ĐIỀU PHỐI (tầng trạng thái): kho dữ liệu trung tâm của Live Scheduler.
/// Giữ ngày đang xem, danh sách ca đã tải, cờ loading/error, ca đang mở chi tiết,
/// và phát sự kiện OnStateChanged để mọi component (lưới + inbox + popup) tự re-render reactive.
/// Scoped theo circuit -> mỗi phiên lễ tân có kho riêng.
/// </summary>
public class SchedulerState
{
    // Thợ ảo "Warteliste" (Sảnh chờ) trong DB mang Id toàn số 0 -> tách ra làm hòm thư điều phối
    public static readonly Guid WartelisteStaffId = Guid.Empty;

    // Ngày đang xem trên Timeline (giờ Berlin)
    public DateOnly SelectedDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public bool IsLoading { get; set; }
    public string? ErrorMessage { get; set; }

    // Toàn bộ ca thô của ngày (đã lọc Cancelled từ tầng dưới)
    public IReadOnlyList<AppointmentTimelineDto> Appointments { get; set; } = [];

    // Danh bạ thợ THẬT đang hoạt động (nạp riêng từ DB, độc lập với ca hẹn).
    // Đây là NGUỒN CHÂN LÝ dựng cột lưới -> ngày trống ca vẫn hiện đủ cột thợ.
    public IReadOnlyList<StaffDto> AllStaff { get; set; } = [];

    // Ca đang được click để mở popup chi tiết (null = không mở)
    public AppointmentTimelineDto? SelectedAppointment { get; set; }

    // ==========================================================
    // DỮ LIỆU DẪN XUẤT (derived) — tách cột thợ khỏi hòm thư điều phối
    // ==========================================================

    /// <summary>
    /// Các cột dọc của lưới = DANH BẠ THỢ THẬT (AllStaff), KHÔNG còn suy ra từ ca hẹn.
    /// Mỗi thợ ghép danh sách ca của riêng mình từ Appointments (rỗng thì cột vẫn hiện, không ca nào).
    /// Nhờ vậy ngày chưa có ca / ca nằm hết ở Sảnh chờ vẫn không làm lưới trắng bóc.
    /// </summary>
    public IReadOnlyList<StaffColumn> StaffColumns =>
        AllStaff
            .Where(s => s.Id != WartelisteStaffId)
            .Select(s => new StaffColumn(
                s.Id,
                s.Name,
                s.Title,
                Appointments.Where(a => a.StaffId == s.Id).ToList()))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Hòm thư điều phối: ca chưa gán thợ (Warteliste) đang chờ lễ tân xếp chỗ.</summary>
    public IReadOnlyList<AppointmentTimelineDto> InboxItems =>
        Appointments
            .Where(a => a.StaffId == WartelisteStaffId)
            .OrderBy(a => a.StartTime)
            .ToList();

    // ==========================================================
    // BÓNG MA KÉO-THẢ (Ticket 02b) — TÁCH HẲN khỏi Appointments (chân lý DB).
    // Kéo bao nhiêu cũng KHÔNG chạm ca thật; thả xong mới gọi 02c ghi DB.
    // ==========================================================

    /// <summary>Ghost đang kéo (null = không kéo). Chỉ lưới đọc để vẽ viền xanh/đỏ preview.</summary>
    public AppointmentPreview? DragPreview { get; private set; }

    /// <summary>
    /// Cập nhật ghost. Dedup bằng value-equality của record: vị trí y hệt lần trước -> bỏ qua,
    /// KHÔNG NotifyStateChanged -> lưới không nháy (guard #2, sau khi JS đã chặn ở tầng ô).
    /// </summary>
    public void SetPreview(AppointmentPreview? preview)
    {
        if (DragPreview == preview) return;   // == trên record = so sánh giá trị
        DragPreview = preview;
        NotifyStateChanged();
    }

    public void ClearPreview() => SetPreview(null);

    // ==========================================================
    // TẢI TOÀN TIỆM (Ticket 02d) — dựng client-side để preview ĐỒNG BỘ 100% chân lý Server Engine.
    // ==========================================================

    /// <summary>
    /// Dựng 3 bản đồ tải toàn tiệm (StaffTimeLine/ChemicalTimeLine/CuttingTimeLine) từ ca IN-MEMORY,
    /// TÁI DÙNG chính <see cref="BookingEngine.BuildTimelines"/> của Domain -> phép chia block/pha KHỚP TUYỆT ĐỐI
    /// với validate ở <c>AppointmentService.ReassignAndRescheduleAsync</c>, không vẽ lại công thức dễ lệch.
    ///
    /// MIRROR SERVER: chỉ đếm ca <c>Confirmed</c> (giống <c>WHERE status='Confirmed'</c>) và LOẠI chính ca đang
    /// kéo (giống <c>excludeAppointmentId</c>). Ca Sảnh chờ (StaffId Empty) VẪN được đếm — đúng chủ trương
    /// "booking chưa gán thợ vẫn giữ chỗ pool chống overbook".
    /// </summary>
    public TimeLinesCtx BuildSalonLoad(Guid excludeAppointmentId)
    {
        var existing = Appointments
            .Where(a => a.AppointmentId != excludeAppointmentId && a.Status == "Confirmed")
            .Select(a => new AppointmentTimeData(
                a.StartTime.DateTime, a.ServiceEnd.DateTime, a.WaitingEnd.DateTime, a.EndTime.DateTime,
                a.IsChemical, a.IsCutting))
            .ToList();

        var (staff, chemical, cutting) = BookingEngine.BuildTimelines(existing);
        return new TimeLinesCtx(staff, chemical, cutting);
    }

    // ==========================================================
    // CƠ CHẾ ĐỒNG BỘ GIAO DIỆN
    // ==========================================================
    public event Action? OnStateChanged;
    public void NotifyStateChanged() => OnStateChanged?.Invoke();
}

/// <summary>
/// Bóng ma khi kéo (Ticket 02b): trạng thái TẠM của lưới khi lễ tân đang rê thẻ, chưa thả.
/// record -> value-equality dùng dedup chặn re-render thừa (xem SchedulerState.SetPreview).
/// (Ticket 03C) Mang <see cref="ValidationReason"/> thay cho bool trần -> lưới biết ĐÚNG lý do
/// đỏ để bơm tooltip; <see cref="IsValid"/> vẫn giữ cho các call-site chỉ cần Đúng/Sai.
/// </summary>
public sealed record AppointmentPreview(
    Guid StaffId,
    DateTimeOffset StartTime,
    TimeSpan Duration,
    ValidationReason Reason,
    bool IsNested = false)   // (04A) ghost LỒNG vào pha Ủ host -> lưới vẽ thụt lề + z cao (mirror khối thật)
{
    public DateTimeOffset EndTime => StartTime + Duration;

    /// <summary>Xanh (được thả) chỉ khi không vướng luật nào.</summary>
    public bool IsValid => Reason == ValidationReason.Valid;
}
