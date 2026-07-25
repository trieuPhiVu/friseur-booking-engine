using FriseurBooking.Application.DTOs;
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
    // THU CỘT PHẢI (Inspector Panel 320px) — nhường bề ngang cho lưới khi lễ tân muốn xem TOÀN BỘ lịch.
    // Chỉ là cờ trình bày: KHÔNG lọc, KHÔNG chạm dữ liệu, cột thợ tự giãn theo flex-1.
    // LUẬT: lựa chọn thu/mở chỉ áp cho State A (Übersicht). Chọn 1 ca -> Inspector (State B) LUÔN bung ra,
    // vì bấm card mà cột vẫn ẩn thì lễ tân không thấy phản hồi nào; đóng Inspector -> trả về đúng
    // trạng thái thu mà lễ tân đã chọn (không phải nhớ bấm lại).
    // ==========================================================

    private bool _rightPanelCollapsed;

    /// <summary>Cột phải có đang ẩn TRÊN MÀN không (= đã chọn thu VÀ không có ca nào đang mở Inspector).</summary>
    public bool RightPanelCollapsed => _rightPanelCollapsed && SelectedAppointment is null;

    /// <summary>
    /// Đảo thu/mở cột phải. Đảo theo trạng thái ĐANG THẤY (<see cref="RightPanelCollapsed"/>) chứ không
    /// theo cờ thô -> bấm nút lúc Inspector đang mở là "thu lại", không phải cú bấm chết.
    /// Thu thì đóng luôn Inspector, nếu không cờ vừa bật đã bị chính ca đang chọn vô hiệu hóa.
    /// </summary>
    public void ToggleRightPanel()
    {
        _rightPanelCollapsed = !RightPanelCollapsed;
        if (_rightPanelCollapsed) SelectedAppointment = null;
        NotifyStateChanged();
    }

    // ==========================================================
    // Ô TÌM KIẾM (Ticket 07B) — lọc client-side các ca TRONG NGÀY ĐANG XEM.
    // Ô Search nằm ở Global Nav (SchedulerLayout) nhưng ghi thẳng vào kho này -> lưới + Sảnh chờ
    // cùng phản ứng qua OnStateChanged, không cần luồng riêng. Full-text cross-day để ticket sau.
    // ==========================================================

    private string _searchQuery = "";

    /// <summary>Từ khóa lọc hiện hành (rỗng = không lọc). Set qua <see cref="SetSearch"/> để bắn re-render.</summary>
    public string SearchQuery => _searchQuery;

    /// <summary>Có đang áp bộ lọc tìm kiếm không (bỏ qua chuỗi toàn khoảng trắng).</summary>
    public bool HasSearch => !string.IsNullOrWhiteSpace(_searchQuery);

    /// <summary>Đặt từ khóa lọc; dedup để gõ trùng giá trị không kích hoạt re-render thừa.</summary>
    public void SetSearch(string? query)
    {
        var next = query ?? "";
        if (_searchQuery == next) return;
        _searchQuery = next;
        NotifyStateChanged();
    }

    /// <summary>
    /// Khớp 1 ca với từ khóa (case-insensitive contains) trên các trường lễ tân hay tra:
    /// tên khách (đầy đủ + ẩn danh), SĐT, mã tra cứu, dịch vụ, tên thợ. Không có từ khóa -> khớp hết.
    /// </summary>
    private bool MatchesSearch(AppointmentTimelineDto a)
    {
        if (!HasSearch) return true;
        var q = _searchQuery.Trim();
        return Contains(a.CustomerName, q)
            || Contains(a.MaskedCustomerName, q)
            || Contains(a.CustomerPhone, q)
            || Contains(a.BookingRef, q)
            || Contains(a.ServiceName, q)
            || Contains(a.StaffName, q);
    }

    private static bool Contains(string? value, string term) =>
        value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    // ==========================================================
    // BỘ LỌC BOARD TOOLBAR (Ticket 07C) — lọc client-side, KHÔNG đụng query DB.
    //  • Mitarbeiter: ẩn/hiện nguyên CỘT thợ (theo Id).
    //  • Status: ẩn ca theo trạng thái (VD giấu Done/NoShow cho gọn — ăn khớp Ticket 05).
    //  • Quelle: ẩn ca theo nguồn đặt (Online/Phone/WalkIn/Internal).
    // Mô hình "tập ẩn": rỗng = hiện tất (mặc định không lọc). Cùng cơ chế reactive như Search
    // (mutate + NotifyStateChanged) -> lưới + Sảnh chờ tự vẽ lại. WartelisteCount vẫn KHÔNG bị lọc.
    // ==========================================================

    private readonly HashSet<Guid> _hiddenStaff = [];
    private readonly HashSet<string> _hiddenStatuses = [];
    private readonly HashSet<string> _hiddenSources = [];

    /// <summary>Cột thợ này có đang hiện không (mặc định hiện; nằm trong tập ẩn -> khuất).</summary>
    public bool IsStaffVisible(Guid staffId) => !_hiddenStaff.Contains(staffId);

    /// <summary>Trạng thái này có đang hiện không (mặc định hiện).</summary>
    public bool IsStatusVisible(string status) => !_hiddenStatuses.Contains(status);

    /// <summary>Nguồn đặt này có đang hiện không (mặc định hiện).</summary>
    public bool IsSourceVisible(string source) => !_hiddenSources.Contains(source);

    /// <summary>Bật/tắt hiển thị 1 cột thợ. Bắn re-render khi tập ẩn đổi.</summary>
    public void ToggleStaff(Guid staffId) => Toggle(_hiddenStaff, staffId);

    /// <summary>Bật/tắt hiển thị 1 trạng thái.</summary>
    public void ToggleStatus(string status) => Toggle(_hiddenStatuses, status);

    /// <summary>Bật/tắt hiển thị 1 nguồn đặt.</summary>
    public void ToggleSource(string source) => Toggle(_hiddenSources, source);

    private void Toggle<T>(HashSet<T> hidden, T value)
    {
        // Đang ẩn -> hiện lại; đang hiện -> ẩn đi. Cả 2 nhánh đều đổi tập nên luôn re-render.
        if (!hidden.Remove(value)) hidden.Add(value);
        NotifyStateChanged();
    }

    /// <summary>Có ít nhất 1 bộ lọc đang bật (khác Search) -> Toolbar hiện nút "zurücksetzen".</summary>
    public bool HasActiveFilters => _hiddenStaff.Count + _hiddenStatuses.Count + _hiddenSources.Count > 0;

    /// <summary>Số cột/trạng thái/nguồn đang bị ẩn theo từng nhóm -> badge đếm trên nút dropdown.</summary>
    public int HiddenStaffCount => _hiddenStaff.Count;
    public int HiddenStatusCount => _hiddenStatuses.Count;
    public int HiddenSourceCount => _hiddenSources.Count;

    /// <summary>Xóa TẤT CẢ bộ lọc (không đụng Search). Chỉ re-render nếu thật sự có gì đang lọc.</summary>
    public void ClearFilters()
    {
        if (!HasActiveFilters) return;
        _hiddenStaff.Clear();
        _hiddenStatuses.Clear();
        _hiddenSources.Clear();
        NotifyStateChanged();
    }

    /// <summary>Khớp 1 ca với bộ lọc Status + Quelle (Mitarbeiter lọc ở tầng cột, không ở đây).</summary>
    private bool MatchesFilters(AppointmentTimelineDto a) =>
        !_hiddenStatuses.Contains(a.Status) && !_hiddenSources.Contains(a.BookingSource);

    // ==========================================================
    // DỮ LIỆU DẪN XUẤT (derived) — tách cột thợ khỏi hòm thư điều phối
    // ==========================================================

    /// <summary>
    /// Các cột dọc của lưới = DANH BẠ THỢ THẬT (AllStaff), KHÔNG còn suy ra từ ca hẹn.
    /// Mỗi thợ ghép danh sách ca của riêng mình từ Appointments (rỗng thì cột vẫn hiện, không ca nào).
    /// Nhờ vậy ngày chưa có ca / ca nằm hết ở Sảnh chờ vẫn không làm lưới trắng bóc.
    /// (07B) Áp bộ lọc tìm kiếm: cột thợ vẫn hiện nguyên nhưng chỉ giữ ca khớp từ khóa.
    /// (07C) Bộ lọc Mitarbeiter ẩn nguyên cột; Status/Quelle lọc ca bên trong cột.
    /// </summary>
    public IReadOnlyList<StaffColumn> StaffColumns =>
        AllStaff
            .Where(s => s.Id != WartelisteStaffId && IsStaffVisible(s.Id))
            .Select(s => new StaffColumn(
                s.Id,
                s.Name,
                s.Title,
                Appointments.Where(a => a.StaffId == s.Id && MatchesSearch(a) && MatchesFilters(a)).ToList()))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Hòm thư điều phối: ca chưa gán thợ (Warteliste) đang chờ lễ tân xếp chỗ.
    /// (Ticket 10 review) NGỦ ĐÔNG — không còn luồng nào đẻ ca StaffId=Guid.Empty (online auto-gán,
    /// walk-in chạm-là-chốt-ghế, kéo-thả chặn thả về sảnh chờ) nên hiện luôn rỗng và KHÔNG component nào
    /// render. Giữ lại (cùng WartelisteCount + backstop engine) để dựng lại hàng chờ rẻ nếu online thêm
    /// option "để tiệm tự xếp". (đã lọc Search 07B + Status/Quelle 07C; Mitarbeiter không áp.)</summary>
    public IReadOnlyList<AppointmentTimelineDto> InboxItems =>
        Appointments
            .Where(a => a.StaffId == WartelisteStaffId && MatchesSearch(a) && MatchesFilters(a))
            .OrderBy(a => a.StartTime)
            .ToList();

    /// <summary>
    /// Số ca đang chờ xếp (Warteliste) của CẢ NGÀY — KHÔNG áp bộ lọc tìm kiếm. Đếm tải trên Toolbar
    /// phải phản ánh khối lượng thực của ngày, không tụt/nhảy theo từ khóa đang gõ.
    /// </summary>
    public int WartelisteCount => Appointments.Count(a => a.StaffId == WartelisteStaffId);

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
                a.IsChemical, a.IsCutting, a.StaffId))
            .ToList();

        // Roster thợ THẬT (kèm năng lực) — bơm vào Engine để dựng timeline PER-STAFF khớp server.
        var roster = AllStaff
            .Where(s => s.Id != WartelisteStaffId)
            .Select(s => new StaffCapability(s.Id, s.IsCutting, s.IsChemical))
            .ToList();

        return BookingEngine.BuildTimelines(existing, roster);
    }

    // ==========================================================
    // NHẬT KÝ HOẠT ĐỘNG (Ticket 08) — dòng chảy Action-Log kiểu Slack ở đáy Cột Phải.
    // v1 là MOCK feed in-memory (chưa có bảng audit DB): Coordinator gieo mẫu lúc khởi động
    // rồi PushActivity mỗi khi có thao tác thật (VD kéo-thả đổi giờ đã xác nhận).
    // ==========================================================

    private readonly List<ActivityLogEntry> _activityLog = [];

    /// <summary>Dòng chảy hoạt động, newest-first (mới nhất đứng đầu).</summary>
    public IReadOnlyList<ActivityLogEntry> ActivityLog => _activityLog;

    /// <summary>Gieo dữ liệu mẫu ban đầu (không flash) — thay sạch list rồi bắn re-render.</summary>
    public void SeedActivityLog(IEnumerable<ActivityLogEntry> entries)
    {
        _activityLog.Clear();
        _activityLog.AddRange(entries);   // caller đưa sẵn theo thứ tự newest-first
        NotifyStateChanged();
    }

    /// <summary>
    /// Đẩy 1 dòng MỚI lên đầu list (flash amber). Gỡ cờ IsNew của các dòng cũ trước để chỉ đúng
    /// dòng vừa vào mới chạy animate-fade-in; record bất biến nên phải "with { IsNew = ... }" thay tại chỗ.
    /// </summary>
    public void PushActivity(ActivityLogEntry entry)
    {
        for (var i = 0; i < _activityLog.Count; i++)
            if (_activityLog[i].IsNew) _activityLog[i] = _activityLog[i] with { IsNew = false };

        _activityLog.Insert(0, entry with { IsNew = true });
        NotifyStateChanged();
    }

    // ==========================================================
    // PHIẾU CHỜ XÁC NHẬN KÉO-THẢ (Ticket 08) — chặn ghi DB tức thì khi thả.
    // OnDrop dựng phiếu này (chưa mutate Appointments) -> DragConfirmModal bật lên; Bestätigen mới
    // gọi ReassignAsync, Abbrechen xóa phiếu và card ở yên chỗ cũ.
    // ==========================================================

    /// <summary>Ca vừa được thả đang CHỜ lễ tân xác nhận (null = không có phiếu -> modal ẩn).</summary>
    public PendingReschedule? PendingReschedule { get; private set; }

    /// <summary>Đặt/xóa phiếu chờ; bắn re-render để modal hiện/ẩn theo.</summary>
    public void SetPendingReschedule(PendingReschedule? pending)
    {
        PendingReschedule = pending;
        NotifyStateChanged();
    }

    // ==========================================================
    // PHIẾU TẠO WALK-IN 1-CHẠM (Ticket 10A) — chạm ô trống trên lưới -> mở QuickWalkinPopover.
    // Chỉ giữ NGỮ CẢNH điểm chạm (thợ + giờ đã snap 15' + toạ độ neo popover); chưa mutate Appointments.
    // Popover đóng = xóa phiếu; Save (10E) mới ghi DB qua Coordinator.
    // ==========================================================

    /// <summary>
    /// (Ticket 10B) Danh sách preset dịch vụ 1-chạm (Top-N theo sortorder) nuôi các chip trên popover.
    /// Nạp 1 LẦN lúc khởi động (ít đổi) qua <c>SchedulerCoordinator</c> -> <c>IPublicCatalogService</c>.
    /// </summary>
    public IReadOnlyList<WalkinPresetDto> WalkinPresets { get; set; } = [];

    /// <summary>Điểm chạm ô trống đang mở popover walk-in (null = popover ẩn).</summary>
    public WalkinDraft? WalkinDraft { get; private set; }

    /// <summary>Mở popover tại điểm chạm. Bỏ chọn ca ở Inspector để không chồng 2 ngữ cảnh.</summary>
    public void OpenWalkinDraft(WalkinDraft draft)
    {
        WalkinDraft = draft;
        SelectedAppointment = null;
        NotifyStateChanged();
    }

    /// <summary>Đóng popover walk-in (hủy/đã lưu xong). Chỉ re-render khi thật sự đang mở.</summary>
    public void CloseWalkinDraft()
    {
        if (WalkinDraft is null) return;
        WalkinDraft = null;
        NotifyStateChanged();
    }

    /// <summary>Các ca của ĐÚNG thợ đang xét (để WalkinSlotAnalyzer soi overlap real-time).
    /// null / không khớp thợ -> rỗng. Chỉ ca Confirmed mới chiếm chỗ thợ (mirror BuildSalonLoad).</summary>
    public IReadOnlyList<AppointmentTimelineDto> NeighborsFor(Guid? staffId) =>
        staffId is { } id
            ? Appointments.Where(a => a.StaffId == id && a.Status == "Confirmed").ToList()
            : [];

    // ==========================================================
    // CƠ CHẾ ĐỒNG BỘ GIAO DIỆN
    // ==========================================================
    public event Action? OnStateChanged;
    public void NotifyStateChanged() => OnStateChanged?.Invoke();
}

/// <summary>
/// (Ticket 10A) Ngữ cảnh 1 lần chạm ô trống để tạo walk-in nhanh. Mang thợ + giờ đã snap 15'
/// (để bơm vào WalkinSlotAnalyzer + tạo ca) và toạ độ NEO popover cạnh ô chạm (AnchorTopPx theo
/// TopPx của giờ đã snap; AnchorLeftPx/WidthPx = mép + bề ngang cột thợ trong vùng lưới).
/// </summary>
public sealed record WalkinDraft(
    Guid StaffId,
    DateTimeOffset StartTime,
    string StaffName,
    double AnchorTopPx,
    double AnchorLeftPx,
    double AnchorWidthPx,
    bool StaffIsCutting = true,     // (Ticket 10D) năng lực thợ cột đã chạm — popover chặn preset lệch vai
    bool StaffIsChemical = true);   // (mặc định true để không phá call-site cũ; Coordinator luôn bơm đúng cờ)

/// <summary>
/// (Ticket 10D) Phiếu XÁC NHẬN tạo walk-in mà <c>QuickWalkinPopover</c> bắn ra khi lễ tân bấm
/// "Speichern": mang thợ + giờ đã snap + preset đã chọn + pha Service SAU ±15' (Q3 — 10E override khi
/// <c>CreateFromMinutes</c>) + cờ đè-active (Q1 — vẫn ghi nhưng đánh dấu double-book).
/// </summary>
public sealed record WalkinConfirmRequest(
    Guid StaffId,
    string StaffName,
    DateTimeOffset StartTime,
    WalkinPresetDto Preset,
    int EffectiveServiceMinutes,   // pha Service sau khi ±15' (sàn 15')
    bool OverlapsActive);          // đè pha active ca cũ -> double-book (cờ cảnh báo + Skin rose khi render)

/// <summary>
/// (Ticket 08) Phiếu chờ xác nhận cho một lần kéo-thả đổi giờ/thợ. Mang đủ dữ liệu để GHI
/// (Appointment/Staff/giờ mới) LẪN để HIỂN THỊ trong <c>DragConfirmModal</c> (tên khách đã ẩn danh,
/// nhãn giờ mới/cũ, tên thợ, cờ đổi-thợ). Dựng ở <c>SchedulerCoordinator.OnDrop</c> sau khi validate.
/// </summary>
public sealed record PendingReschedule(
    Guid AppointmentId,
    Guid StaffId,
    DateTimeOffset NewStartTime,
    string CustomerName,     // đã ẩn danh (MaskedCustomerName) — giữ GDPR trên màn công cộng
    string NewTimeLabel,     // "14:30–15:15"
    string StaffName,        // tên cột thợ đích
    bool StaffChanged,       // ca đổi sang thợ khác (không chỉ đổi giờ) -> modal nêu rõ Mitarbeiter
    string OldTimeLabel);    // "13:00–13:45" — chỗ cũ (dự phòng hiển thị/nhật ký)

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
