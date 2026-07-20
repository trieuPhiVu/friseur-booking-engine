using FriseurBooking.Domain.Entities.DTOs;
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
    // CƠ CHẾ ĐỒNG BỘ GIAO DIỆN
    // ==========================================================
    public event Action? OnStateChanged;
    public void NotifyStateChanged() => OnStateChanged?.Invoke();
}
