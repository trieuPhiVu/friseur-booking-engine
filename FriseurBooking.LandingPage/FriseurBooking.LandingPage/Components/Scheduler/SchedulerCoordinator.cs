using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Results;
using FriseurBooking.Domain.Services;
using FriseurBooking.Domain.ValueObjects;
using FriseurBooking.LandingPage.Hubs;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.SignalR;
using Microsoft.JSInterop;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Người điều phối (Coordinator) của Live Scheduler: cầu nối giữa hòm thư trạng thái
/// (SchedulerState) và tầng nghiệp vụ (IAppointmentService). Chịu trách nhiệm nạp/đổi ngày,
/// làm mới, bật/tắt popup chi tiết, và kéo-thả gán thợ + tịnh tiến ca (optimistic + SignalR)
/// — luôn NotifyStateChanged để UI vẽ lại.
/// </summary>
public class SchedulerCoordinator(
    SchedulerState state,
    IAppointmentService appointmentService,
    IStaffService staffService,
    IPublicCatalogService publicCatalogService,
    IBookingService bookingService,
    IHubContext<SchedulerHub> schedulerHub,
    ICurrentUser currentUser,
    IDateTimeProvider dateTimeProvider) : IDisposable
{
    // Token của LẦN TẢI đang bay dở. Mỗi lần Load mới sẽ hủy token này -> chống race
    // "đổi ngày liên tục": query của ngày bấm trước bị hủy, không còn cơ chèn đè kết quả ngày mới.
    private CancellationTokenSource? _loadCts;

    /// <summary>
    /// Dấu vân tay của MÀN Live-Dispatch này (coordinator là Scoped -> mỗi circuit/tab một giá trị).
    /// Đi kèm mọi broadcast để máy nhận biết tín hiệu do CHÍNH NÓ gây ra hay do máy khác: tự mình đổi ca
    /// thì không kêu chuông (đã thấy kết quả lạc quan ngay trên lưới), máy khác đổi mới kêu.
    /// </summary>
    public string OriginId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Khởi động lần đầu: ghim ngày về "hôm nay" giờ Berlin rồi nạp Timeline.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        state.SelectedDate = DateOnly.FromDateTime(dateTimeProvider.GetBerlinNow());
        await LoadAsync(cancellationToken);

        // (Ticket 10B) Nạp preset walk-in 1 LẦN cho phiên (ít đổi) — nuôi các chip trên QuickWalkinPopover.
        await EnsureWalkinPresetsAsync();

        // (Ticket 08) Gieo dòng chảy hoạt động 1 lần cho phiên (không đè khi đã có log thật đẩy vào).
        if (state.ActivityLog.Count == 0)
            state.SeedActivityLog(ActivityLogMock.Seed(NowBerlin()));
    }

    /// <summary>
    /// (Ticket 10B) Nạp Top-N preset walk-in vào kho (idempotent: đã có thì bỏ qua). Lỗi repo -> im lặng
    /// giữ danh sách rỗng: popover vẫn mở được, chỉ báo "Keine Dienste verfügbar" thay vì làm sập màn.
    /// </summary>
    private async Task EnsureWalkinPresetsAsync()
    {
        if (state.WalkinPresets.Count > 0) return;
        var result = await publicCatalogService.GetWalkinPresetsAsync();
        if (result.IsSuccess) state.WalkinPresets = result.Value ?? [];
    }

    /// <summary>Mốc "bây giờ" giờ Berlin mang offset Berlin — dùng cho nhãn thời gian nhật ký hoạt động.</summary>
    private DateTimeOffset NowBerlin()
    {
        var now = dateTimeProvider.GetBerlinNow();
        return new DateTimeOffset(now, dateTimeProvider.BerlinTimeZone.GetUtcOffset(now));
    }

    /// <summary>Nạp lại Timeline cho đúng ngày đang chọn trong hòm thư.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        // Hủy lần tải trước (nếu còn đang chạy) rồi mở token mới, link với token của component
        // để khi component dispose thì query cũng tự tắt theo.
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loadCts = cts;
        var token = cts.Token;

        state.IsLoading = true;
        state.ErrorMessage = null;
        state.NotifyStateChanged();

        try
        {
            // Nổ máy SONG SONG: Timeline của ngày + danh bạ thợ. Cả hai là hot-task chạy đồng thời.
            // Danh bạ thợ ít đổi -> chỉ nạp lần đầu (khi AllStaff còn rỗng), các lần sau tái dùng cache
            // để đổi ngày cho nhẹ DB.
            var timelineTask = appointmentService.GetDailyTimelineAsync(state.SelectedDate, token);
            var staffTask = state.AllStaff.Count == 0
                ? staffService.GetActiveStaffAsync(token)
                : Task.FromResult(Result<IReadOnlyList<StaffDto>>.Success(state.AllStaff));

            // Task.WhenAll QUAN SÁT ngoại lệ của CẢ HAI task -> dù 1 task nổ lỗi bất ngờ thì task kia
            // không bị bỏ rơi thành Unobserved Exception. Chờ xong cả hai rồi mới đọc .Result an toàn.
            await Task.WhenAll(timelineTask, staffTask);

            // Chốt chặn race: nếu lần tải này đã bị một lần tải mới hơn thay thế (token bị hủy),
            // thì bỏ kết quả cũ, KHÔNG đụng vào state (để lần tải sau toàn quyền điều khiển spinner + data).
            token.ThrowIfCancellationRequested();

            var timelineResult = timelineTask.Result;
            var staffResult = staffTask.Result;

            // Danh bạ thợ: thành công thì cập nhật, thất bại thì giữ nguyên cache cũ (đừng xóa trắng cột).
            if (staffResult.IsSuccess)
            {
                state.AllStaff = staffResult.Value ?? [];
            }

            state.Appointments = timelineResult.IsSuccess ? timelineResult.Value ?? [] : [];

            // Gộp lỗi: ưu tiên báo lỗi Timeline; nếu Timeline ổn mà danh bạ thợ hỏng thì báo lỗi thợ.
            state.ErrorMessage = timelineResult.IsFailure
                ? timelineResult.ErrorInfo?.Description ?? "Lỗi không tải được lịch hẹn."
                : staffResult.IsFailure
                    ? staffResult.ErrorInfo?.Description ?? "Lỗi không tải được danh sách nhân viên."
                    : null;

            state.IsLoading = false;
            state.NotifyStateChanged();
        }
        catch (OperationCanceledException)
        {
            // Bị lần tải mới hơn (hoặc component dispose) hủy -> im lặng nhường sân.
            // Không set IsLoading = false vì lần tải mới đang giữ quyền hiển thị spinner.
        }
    }

    /// <summary>Nhảy tới một ngày cụ thể (từ ô date picker).</summary>
    public Task GoToDateAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        state.SelectedDate = date;
        return LoadAsync(cancellationToken);
    }

    /// <summary>Nút mũi tên: lùi/tiến số ngày (âm = lùi).</summary>
    public Task ShiftDayAsync(int deltaDays, CancellationToken cancellationToken = default)
    {
        state.SelectedDate = state.SelectedDate.AddDays(deltaDays);
        return LoadAsync(cancellationToken);
    }

    /// <summary>Về đúng hôm nay (giờ Berlin).</summary>
    public Task GoToTodayAsync(CancellationToken cancellationToken = default)
        => GoToDateAsync(DateOnly.FromDateTime(dateTimeProvider.GetBerlinNow()), cancellationToken);

    /// <summary>Làm mới thủ công (nút ⟳) cho đúng ngày đang xem.</summary>
    public Task RefreshAsync(CancellationToken cancellationToken = default) => LoadAsync(cancellationToken);

    /// <summary>
    /// Xử lý tín hiệu SignalR đẩy về: chỉ nạp lại khi ca vừa thay đổi rơi đúng ngày đang xem,
    /// tránh reload vô ích khi lễ tân đang xem ngày khác.
    /// </summary>
    public Task OnAppointmentsChangedAsync(DateOnly changedDate, CancellationToken cancellationToken = default)
        => changedDate == state.SelectedDate ? LoadAsync(cancellationToken) : Task.CompletedTask;

    // ==========================================================
    // KÉO-THẢ PREVIEW (Ticket 02b) — chỉ tính ghost + tô màu; ghi DB là việc của 02d/02c.
    // ==========================================================

    // Ca đang được rê (nguồn suy duration + để LOẠI CHÍNH NÓ khỏi check va chạm). null = không kéo.
    private AppointmentTimelineDto? _dragged;

    // Ảnh chụp TẢI TOÀN TIỆM + phân rã 3 pha của ca đang kéo — dựng 1 LẦN lúc BeginDrag (các ca khác
    // đứng yên suốt phiên kéo) rồi tái dùng cho mọi OnPreviewMoved/OnDrop -> khỏi build lại mỗi lần rê ô.
    private TimeLinesCtx? _salonLoad;
    private AppointmentTimeSegment? _draggedSegment;

    /// <summary>Ghim ca đang kéo + dựng sẵn tải toàn tiệm (loại chính nó) để preview đồng bộ Server Engine.</summary>
    public void BeginDrag(AppointmentTimelineDto appointment)
    {
        _dragged = appointment;
        _salonLoad = state.BuildSalonLoad(appointment.AppointmentId);
        // Phân rã 3 pha KHỚP server (CreateFromDateTimeBounds): .DateTime = giờ treo tường Berlin của DTO.
        _draggedSegment = AppointmentTimeSegment.CreateFromDateTimeBounds(
            appointment.StartTime.DateTime, appointment.ServiceEnd.DateTime,
            appointment.WaitingEnd.DateTime, appointment.EndTime.DateTime);
    }

    /// <summary>JS (02a) gọi khi bắt đầu kéo — chỉ biết id -> tra DTO từ kho để suy duration + loại chính nó.</summary>
    [JSInvokable]
    public void OnDragStart(Guid appointmentId)
    {
        var appt = state.Appointments.FirstOrDefault(a => a.AppointmentId == appointmentId);
        if (appt is not null) BeginDrag(appt);
    }

    /// <summary>
    /// JS (02a) gọi khi THẢ trúng lưới: quy (staffIndex, block đã snap) -> (StaffId, giờ bắt đầu Berlin)
    /// rồi giao cho <see cref="ReassignAsync"/> ghi DB kiểu lạc quan (02d).
    /// TRUST BOUNDARY: staffIndex/block đến từ JS -> KHÔNG tin, chặn miền TRƯỚC khi dựng thời gian.
    /// </summary>
    [JSInvokable]
    public Task OnDrop(Guid appointmentId, int staffIndex, int block)
    {
        var dragged = _dragged;
        var cols = state.StaffColumns;

        if (dragged is null || dragged.AppointmentId != appointmentId
            || staffIndex < 0 || staffIndex >= cols.Count || !TimelineLayout.IsStartBlock(block))
        {
            EndDrag();
            return Task.CompletedTask;   // thả vào ô/cột vô lệ -> bỏ, không ghi
        }

        var col = cols[staffIndex];
        var duration = dragged.EndTime - dragged.StartTime;

        // Giải ĐÚNG block preview đã tô (Magnet Snap) rồi validate LẦN CUỐI — dùng cache (_salonLoad) khi CÒN sống,
        // nên phải làm TRƯỚC EndDrag. Ô đỏ -> CHẶN THẢ tại client, khỏi tốn round-trip + tránh nháy snap-back.
        var effectiveBlock = ResolveEffectiveBlock(dragged, col, block, duration);
        var newStart = TimelineLayout.StartOfBlock(state.SelectedDate, effectiveBlock, dateTimeProvider.BerlinTimeZone);
        var valid = EvaluatePreview(dragged, col, effectiveBlock, newStart, duration) == ValidationReason.Valid;

        EndDrag();   // dọn ghost/preview + nhả cache; Appointments chỉ đổi khi lễ tân Bestätigen.

        if (!valid) return Task.CompletedTask;   // client tự chặn (viền đỏ) -> không ghi, khối đứng yên

        // Thả trúng đúng chỗ cũ (cùng thợ + cùng giờ) -> không có gì đổi, khỏi phiền modal xác nhận.
        if (col.StaffId == dragged.StaffId && newStart == dragged.StartTime) return Task.CompletedTask;

        // (Ticket 08) KHÔNG ghi DB ngay khi thả — dựng PHIẾU CHỜ rồi bật DragConfirmModal. Vì chưa mutate
        // state.Appointments nên card đứng yên chỗ CŨ tới khi Bestätigen; Abbrechen chỉ cần xóa phiếu.
        var end = newStart + duration;
        state.SetPendingReschedule(new PendingReschedule(
            appointmentId,
            col.StaffId,
            newStart,
            dragged.MaskedCustomerName,
            $"{newStart:HH:mm}–{end:HH:mm}",
            col.Name,
            dragged.StaffId != col.StaffId,
            $"{dragged.StartTime:HH:mm}–{dragged.EndTime:HH:mm}"));
        return Task.CompletedTask;
    }

    /// <summary>
    /// (Ticket 08) Lễ tân bấm "Bestätigen" trong modal: xóa phiếu chờ, ghi DB qua <see cref="ReassignAsync"/>
    /// (optimistic + Serializable tx). Server OK -> đẩy 1 dòng amber "verschoben" lên nhật ký hoạt động
    /// (flash). Server từ chối -> ReassignAsync đã snap-back + báo lỗi nên KHÔNG ghi log.
    /// </summary>
    public async Task ConfirmRescheduleAsync(CancellationToken cancellationToken = default)
    {
        var pending = state.PendingReschedule;
        if (pending is null) return;
        state.SetPendingReschedule(null);

        var ok = await ReassignAsync(pending.AppointmentId, pending.StaffId, pending.NewStartTime, cancellationToken);
        if (!ok) return;

        var badges = new List<string> { pending.NewTimeLabel };
        if (pending.StaffChanged) badges.Add($"→ {pending.StaffName}");

        state.PushActivity(new ActivityLogEntry(
            Guid.NewGuid(), currentUser.ActorName, IsBot: false, ActivityCategory.Rescheduled,
            "hat den Termin von", pending.CustomerName, "verschoben",
            badges, NowBerlin()));
    }

    /// <summary>(Ticket 08) "Abbrechen": xóa phiếu chờ. Card giữ nguyên chỗ cũ (chưa hề mutate Appointments).</summary>
    public void CancelReschedule() => state.SetPendingReschedule(null);

    /// <summary>
    /// Kéo-thả gán thợ + tịnh tiến ca (Ticket 02d), theo lối LẠC QUAN:
    ///  1. Vá <see cref="SchedulerState.Appointments"/> tại chỗ (đổi StaffId + tịnh tiến 3 pha) -> khối hiện tức thì.
    ///  2. Gọi backend chân lý (Serializable tx, re-validate 8 tầng luật) — <see cref="IAppointmentService.ReassignAndRescheduleAsync"/>.
    ///  3. Server từ chối -> SNAP-BACK: khôi phục ảnh chụp cũ + hiện lý do lỗi.
    ///  4. Server OK -> broadcast SignalR cho các máy khác tự nạp lại.
    /// Self-echo (máy này cũng nhận broadcast) là idempotent: LoadAsync nạp lại đúng bản DB vừa ghi.
    /// </summary>
    public async Task<bool> ReassignAsync(Guid appointmentId, Guid staffId, DateTimeOffset newStartTime,
        CancellationToken cancellationToken = default)
    {
        // ẢNH CHỤP để revert: gán lại tham chiếu list cũ là đủ (list bất biến, luôn tạo mới khi mutate).
        var snapshot = state.Appointments;
        var current = snapshot.FirstOrDefault(a => a.AppointmentId == appointmentId);
        if (current is null) return false;   // ca đã biến mất (máy khác vừa đổi) -> không có gì để kéo

        // Tịnh tiến NGUYÊN KHỐI cả 3 pha theo delta (mirror Appointment.Reschedule(newStart) ở backend).
        var delta = newStartTime - current.StartTime;
        var staff = state.AllStaff.FirstOrDefault(s => s.Id == staffId);
        var optimistic = current with
        {
            StaffId = staffId,
            StaffName = staff?.Name ?? current.StaffName,
            StaffTitle = staff?.Title ?? current.StaffTitle,
            StartTime = current.StartTime + delta,
            ServiceEnd = current.ServiceEnd + delta,
            WaitingEnd = current.WaitingEnd + delta,
            EndTime = current.EndTime + delta,
        };

        // (1) Cập nhật LẠC QUAN: thay đúng 1 ca, giữ nguyên thứ tự -> khối nhảy sang cột/giờ mới tức thì.
        state.Appointments = snapshot
            .Select(a => a.AppointmentId == appointmentId ? optimistic : a)
            .ToList();
        state.ErrorMessage = null;
        state.NotifyStateChanged();

        // (2) Chân lý ở backend
        var result = await appointmentService.ReassignAndRescheduleAsync(
            appointmentId, staffId, newStartTime, cancellationToken);

        if (result.IsFailure)
        {
            // (3) SNAP-BACK: trả khối về đúng chỗ cũ + nêu lý do (viền lỗi/toast trên page).
            state.Appointments = snapshot;
            state.ErrorMessage = result.ErrorInfo?.Description ?? "Không thể xếp ca vào ô này.";
            state.NotifyStateChanged();
            return false;
        }

        // (4) OK -> báo các máy khác. Nuốt lỗi kênh live: ghi DB đã xong, không được làm hỏng kết quả.
        await BroadcastAppointmentsChangedAsync(newStartTime);
        return true;
    }

    /// <summary>
    /// Bắn tín hiệu "có ca đổi" kèm ngày (giờ Berlin) tới mọi màn Live-Dispatch đang mở
    /// (tái dùng contract của BookingCoordinator: string "yyyy-MM-dd" + originId trên AppointmentsChanged).
    /// Kèm <see cref="OriginId"/> để chính màn vừa thao tác nhận lại tín hiệu mà KHÔNG kêu chuông.
    /// </summary>
    private async Task BroadcastAppointmentsChangedAsync(DateTimeOffset newStartTime)
    {
        try
        {
            var berlinTime = TimeZoneInfo.ConvertTime(newStartTime, dateTimeProvider.BerlinTimeZone);
            var changedDate = DateOnly.FromDateTime(berlinTime.DateTime).ToString("yyyy-MM-dd");
            await schedulerHub.Clients.All.SendAsync(SchedulerHub.AppointmentsChanged, changedDate, OriginId);
        }
        catch
        {
            // Bỏ qua: ca đã ghi xong, chỉ mất cập nhật tức thời (các máy còn nút ⟳).
        }
    }

    /// <summary>
    /// (Ticket 11A) Đổi trạng thái CUỐI của ca (Fertig / No-Show / Storno) theo lối LẠC QUAN — mirror
    /// <see cref="ReassignAsync"/>:
    ///  1. Vá <see cref="SchedulerState.Appointments"/> tại chỗ: Cancelled -> gỡ khỏi lưới (khớp repo lọc
    ///     Cancelled ở tầng dưới) + đóng Inspector; Done/NoShow -> giữ khối, đổi badge (NoShow cộng luôn
    ///     1 lần đếm để chip hiện ngay) + để footer tự ẩn (chỉ ca Confirmed mới có nút).
    ///  2. Gọi backend chân lý <see cref="IAppointmentService.ChangeStatusAsync"/> (Serializable tx, hành vi Domain).
    ///  3. Server từ chối -> SNAP-BACK ảnh chụp cũ + mở lại ca + nêu lý do.
    ///  4. Server OK -> broadcast cho các máy tự nạp lại (self-echo idempotent: LoadAsync trả về đúng bản DB).
    /// </summary>
    public async Task<bool> ChangeStatusAsync(Guid appointmentId, string newStatus,
        CancellationToken cancellationToken = default)
    {
        // ẢNH CHỤP để revert: gán lại tham chiếu list cũ là đủ (list bất biến, luôn tạo mới khi mutate).
        var snapshot = state.Appointments;
        var current = snapshot.FirstOrDefault(a => a.AppointmentId == appointmentId);
        if (current is null) return false;   // ca đã biến mất (máy khác vừa đổi) -> không có gì để đổi

        var isCancelled = newStatus == "Cancelled";
        var optimistic = current with
        {
            Status = newStatus,
            // NoShow: cộng ngay 1 để chip "×No-Show" bật tức thì; reload sau đó vẫn là chân lý.
            NoShowCount = newStatus == "NoShow" ? current.NoShowCount + 1 : current.NoShowCount,
        };

        // (1) Cập nhật LẠC QUAN
        state.Appointments = isCancelled
            ? snapshot.Where(a => a.AppointmentId != appointmentId).ToList()
            : snapshot.Select(a => a.AppointmentId == appointmentId ? optimistic : a).ToList();

        // Inspector: Cancelled biến mất -> đóng; còn lại -> trỏ sang bản đã vá (badge mới, footer tự ẩn).
        if (state.SelectedAppointment?.AppointmentId == appointmentId)
            state.SelectedAppointment = isCancelled ? null : optimistic;
        state.ErrorMessage = null;
        state.NotifyStateChanged();

        // (2) Chân lý ở backend
        var result = await appointmentService.ChangeStatusAsync(appointmentId, newStatus, cancellationToken);

        if (result.IsFailure)
        {
            // (3) SNAP-BACK: trả list về cũ + mở lại đúng ca (nếu đang xem) + nêu lý do.
            state.Appointments = snapshot;
            if (state.SelectedAppointment is null || state.SelectedAppointment.AppointmentId == appointmentId)
                state.SelectedAppointment = current;
            state.ErrorMessage = result.ErrorInfo?.Description ?? "Không thể đổi trạng thái ca này.";
            state.NotifyStateChanged();
            return false;
        }

        // (4) OK -> báo các máy khác tự nạp lại (nuốt lỗi kênh live: DB đã ghi xong).
        await BroadcastAppointmentsChangedAsync(current.StartTime);

        // (5) (Ticket 11B) Nhật ký hoạt động cho ĐỔI-STATUS — mang actor THẬT (thay literal "Empfang").
        //     Ghi ch.A hoãn log này sang B vì cần biết "ai bấm" + thiếu category Done/NoShow (nay đã thêm).
        var (category, suffix) = newStatus switch
        {
            "Done" => (ActivityCategory.Done, "als erledigt markiert"),
            "NoShow" => (ActivityCategory.NoShow, "als No-Show markiert"),
            "Cancelled" => (ActivityCategory.Cancelled, "storniert"),
            _ => (ActivityCategory.Rescheduled, "aktualisiert"),
        };
        state.PushActivity(new ActivityLogEntry(
            Guid.NewGuid(), currentUser.ActorName, IsBot: false, category,
            "hat den Termin von", current.MaskedCustomerName, suffix,
            new List<string> { $"{current.StartTime:HH:mm}" }, NowBerlin()));

        return true;
    }

    /// <summary>Kết thúc/hủy kéo -> nhả ca + ảnh chụp tải + xoá ghost.</summary>
    public void EndDrag()
    {
        _dragged = null;
        _salonLoad = null;
        _draggedSegment = null;
        state.ClearPreview();
    }

    /// <summary>
    /// JS bắn về mỗi khi con trỏ nhảy sang ô mới (staffIndex + block ngón tay ĐÃ snap ở client).
    /// Áp Smart Balanced Magnet Snap để suy block hiệu lực, rồi bật preview + tô màu.
    /// Validate NHẸ = gợi ý màu tức thì; chân lý vẫn là 02c (Serializable tx).
    /// </summary>
    [JSInvokable]
    public void OnPreviewMoved(int staffIndex, int block)
    {
        var cols = state.StaffColumns;

        // TRUST BOUNDARY: staffIndex & block đến từ JS -> KHÔNG tin. Chặn miền TRƯỚC khi dựng thời gian,
        // nếu không block khổng lồ -> block*30 tràn int / AddMinutes ném -> SẬP CIRCUIT.
        if (_dragged is null
            || staffIndex < 0 || staffIndex >= cols.Count
            || !TimelineLayout.IsStartBlock(block))
        {
            state.ClearPreview();
            return;
        }

        var col = cols[staffIndex];
        var duration = _dragged.EndTime - _dragged.StartTime;

        // Magnet Snap: có thể HÚT về block gốc thay vì đi theo ngón tay (xem ResolveEffectiveBlock).
        var effectiveBlock = ResolveEffectiveBlock(_dragged, col, block, duration);
        var start = TimelineLayout.StartOfBlock(state.SelectedDate, effectiveBlock, dateTimeProvider.BerlinTimeZone);

        // (04A) Ghost có LỒNG vào pha Ủ của host cùng cột không? -> lưới vẽ thụt lề (mirror khối thật).
        var nested = TimelineLayout.FindWaitingHost(
            start, start + duration, col.Items, _dragged.AppointmentId) is not null;

        state.SetPreview(new AppointmentPreview(
            col.StaffId, start, duration,
            EvaluatePreview(_dragged, col, effectiveBlock, start, duration), nested));
    }

    [JSInvokable]
    public void OnPreviewCleared() => EndDrag();

    // ==========================================================
    // TẠO WALK-IN 1-CHẠM (Ticket 10A) — chạm Ô TRỐNG trên lưới -> mở QuickWalkinPopover.
    // ==========================================================

    /// <summary>
    /// JS (10A) bắn về khi lễ tân CHẠM 1 ô trống (không phải card): quy (staffIndex + Y trong lưới) ->
    /// (StaffId, giờ bắt đầu Berlin đã SNAP 15') rồi mở phiếu walk-in tại điểm chạm.
    /// TRUST BOUNDARY: staffIndex/relY đến từ JS -> KHÔNG tin, chặn miền + snap TRƯỚC khi dựng thời gian.
    /// Chặn tạo ca ở QUÁ KHỨ khi đang xem hôm nay (mirror cutoff kéo-thả, KHÔNG 45' lead — lễ tân xếp sát block hiện tại).
    /// </summary>
    [JSInvokable]
    public void OnEmptySlotClick(int staffIndex, double relY, double anchorLeftPx, double anchorWidthPx)
    {
        var cols = state.StaffColumns;
        if (staffIndex < 0 || staffIndex >= cols.Count) return;

        var start = TimelineLayout.TimeFromClickY(state.SelectedDate, relY, dateTimeProvider.BerlinTimeZone);
        if (start is null) return;   // ngoài giờ mở cửa / sau 18:45 -> bỏ chạm

        // Không mở phiếu ở block đã trôi qua (đang xem hôm nay).
        var now = dateTimeProvider.GetBerlinNow();
        if (state.SelectedDate == DateOnly.FromDateTime(now))
        {
            var nowOffset = new DateTimeOffset(now, dateTimeProvider.BerlinTimeZone.GetUtcOffset(now));
            if (TimelineLayout.BlockOf(start.Value) < TimelineLayout.CutoffBlock(nowOffset)) return;
        }

        var col = cols[staffIndex];
        // Năng lực thợ cột đã chạm (StaffColumn không mang cờ này) -> tra từ danh bạ thật để popover
        // chặn preset LỆCH VAI (cắt trên ghế hóa chất...). Không tìm thấy -> coi như đủ vai (không chặn oan).
        var staff = state.AllStaff.FirstOrDefault(s => s.Id == col.StaffId);
        state.OpenWalkinDraft(new WalkinDraft(
            col.StaffId, start.Value, col.Name,
            TimelineLayout.TopPx(start.Value), anchorLeftPx, anchorWidthPx,
            StaffIsCutting: staff?.IsCutting ?? true,
            StaffIsChemical: staff?.IsChemical ?? true));
    }

    /// <summary>(Ticket 10D) Đóng popover walk-in (ESC / click-ngoài / ✕) — chưa hề mutate Appointments.</summary>
    public void CancelWalkin() => state.CloseWalkinDraft();

    /// <summary>
    /// (Ticket 10E) Lễ tân bấm "Speichern": ĐÓNG popover -> ghi DB THẬT qua
    /// <see cref="IBookingService.CreateWalkinBookingAsync"/> (BookingContext=AdminOverride, CHO double-book
    /// nhưng GIỮ hard-constraint năng lực thợ, re-validate trong Serializable tx). Ghi OK -> thêm LẠC QUAN
    /// card vào <see cref="SchedulerState.Appointments"/> (hiện ngay không đợi round-trip SignalR), đẩy 1 dòng
    /// nhật ký "Walk-in angelegt", rồi <see cref="BroadcastAppointmentsChangedAsync"/> cho các máy khác
    /// (self-echo nạp lại đúng bản DB -> thay card lạc quan bằng chân lý). Ghi hỏng -> nêu lý do, KHÔNG thêm card.
    /// </summary>
    public async Task CreateWalkinAsync(WalkinConfirmRequest request, CancellationToken cancellationToken = default)
    {
        state.CloseWalkinDraft();

        // (1) Chân lý ở backend — Serializable tx re-validate + ghi iswalkin=true + bookingsource='WalkIn'.
        var result = await bookingService.CreateWalkinBookingAsync(new CreateWalkinBookingRequest
        {
            ServiceId = request.Preset.Id,
            StaffId = request.StaffId,
            StartTime = request.StartTime,
            ServiceMinutes = request.EffectiveServiceMinutes,
        }, cancellationToken);

        if (result.IsFailure)
        {
            // Chối (VD lệch vai server bắt lại) -> nêu lý do, không đụng lưới. Popover đã đóng, lễ tân thử lại.
            state.ErrorMessage = result.ErrorInfo?.Description ?? "Walk-in konnte nicht angelegt werden.";
            state.NotifyStateChanged();
            return;
        }

        // (2) THÊM LẠC QUAN card vào lưới ngay (khỏi đợi SignalR). Self-echo LoadAsync sẽ thay bằng bản DB.
        state.Appointments = [.. state.Appointments, BuildOptimisticWalkin(result.Value, request)];
        state.ErrorMessage = null;

        // (3) Nhật ký hoạt động (flash) — kèm badge giờ + thời lượng, cảnh báo Doppelt khi đè pha active (Q1).
        var badges = new List<string>
        {
            $"{request.StartTime:HH:mm}",
            $"{request.EffectiveServiceMinutes}m · {request.Preset.Name}",
        };
        if (request.OverlapsActive) badges.Add("⚠ Doppelt");

        state.PushActivity(new ActivityLogEntry(
            Guid.NewGuid(), currentUser.ActorName, IsBot: false, ActivityCategory.Created,
            "hat einen Walk-in für", request.StaffName, "angelegt",
            badges, NowBerlin()));

        // (4) Báo các máy khác (và chính mình) nạp lại. Nuốt lỗi kênh live: ca đã ghi xong.
        await BroadcastAppointmentsChangedAsync(request.StartTime);
    }

    /// <summary>
    /// Dựng card walk-in LẠC QUAN để vẽ ngay sau khi ghi DB (chưa đợi reload). Footprint 3 pha tính theo
    /// block 30' KHỚP <c>BookingService.CreateWalkinBookingAsync</c> (svc từ EffectiveServiceMinutes, các pha
    /// khác từ preset) nên vị trí/độ cao card trùng khít bản DB. Chỉ sống tới lần LoadAsync kế (self-echo).
    /// </summary>
    private AppointmentTimelineDto BuildOptimisticWalkin(Guid appointmentId, WalkinConfirmRequest request)
    {
        var preset = request.Preset;
        var seg = AppointmentTimeSegment.CreateFromMinutes(
            request.EffectiveServiceMinutes, preset.WaitingMinutes, preset.StylingMinutes, preset.BufferMinutes);

        const int blockMinutes = 30;
        var start = request.StartTime;
        var serviceEnd = start.AddMinutes(Math.Max(1, seg.ServiceBlocks) * blockMinutes);
        var waitingEnd = serviceEnd.AddMinutes(seg.WaitingBlocks * blockMinutes);
        var endTime = waitingEnd.AddMinutes(seg.StylingBlocks * blockMinutes);

        var staff = state.AllStaff.FirstOrDefault(s => s.Id == request.StaffId);

        return new AppointmentTimelineDto
        {
            AppointmentId = appointmentId,
            BookingRef = "",
            StaffId = request.StaffId,
            StaffName = request.StaffName,
            StaffTitle = staff?.Title ?? "",
            StartTime = start,
            ServiceEnd = serviceEnd,
            WaitingEnd = waitingEnd,
            EndTime = endTime,
            Status = "Confirmed",
            IsWalkIn = true,
            BookingSource = "WalkIn",
            PriceAtBooking = preset.DisplayPrice ?? "",
            CustomerId = Guid.Empty,
            CustomerName = "Laufkundschaft",
            MaskedCustomerName = "Laufkundschaft",
            CustomerPhone = "",
            NoShowCount = 0,
            ServiceName = preset.Name,
            TotalDurationMinutes = request.EffectiveServiceMinutes + preset.WaitingMinutes + preset.StylingMinutes,
            IsMultiPhase = preset.WaitingMinutes > 0 || preset.StylingMinutes > 0,
            IsChemical = preset.IsChemical,
            IsCutting = preset.IsCutting,
            MaxParallelSlots = 1,
        };
    }

    /// <summary>
    /// SMART BALANCED MAGNET SNAP (Ticket 02d) — quyết định block preview/thả cuối cùng:
    ///
    /// • Ca từ SẢNH CHỜ (StaffId == Empty): khách đã cam kết GIỜ khi đặt online, sảnh chờ chỉ thiếu THỢ
    ///   -> kéo vào cột thợ = GÁN THỢ, GIỮ NGUYÊN giờ gốc. KHÔNG dùng bán kính ±1: thẻ đến từ danh sách
    ///   Sảnh chờ (xếp theo thứ tự, KHÔNG theo giờ) nên Y ngón tay vô nghĩa về mặt thời gian -> luôn HÚT
    ///   về giờ gốc. Ngoại lệ chống-kẹt-ngón: ô giờ gốc trên cột thợ MỚI vướng (bận / quá cap) -> nhả theo
    ///   ngón tay để lễ tân tự xếp sang ô trống khác.
    ///
    /// • Ca ĐÃ TRÊN LƯỚI (đã có thợ): kéo đi = cố tình ĐỔI GIỜ -> ăn 100% theo tọa độ ngón tay.
    /// </summary>
    private int ResolveEffectiveBlock(AppointmentTimelineDto dragged, StaffColumn col, int fingerBlock, TimeSpan duration)
    {
        // Ca đã có thợ -> Reschedule chủ đích: luôn theo ngón tay (grabDY ở 02a lo giữ hàng).
        if (dragged.StaffId != SchedulerState.WartelisteStaffId) return fingerBlock;

        var originalBlock = TimelineLayout.BlockOf(dragged.StartTime);
        if (!TimelineLayout.IsStartBlock(originalBlock)) return fingerBlock;   // giờ gốc phi lý -> theo ngón tay

        // HÚT về giờ gốc CHỈ KHI ô đó HỢP LỆ HOÀN TOÀN (va chạm cột + cap toàn tiệm);
        // vướng bất kỳ luật nào -> nhả theo ngón tay để lễ tân rảnh tay né sang ô xanh khác.
        var originalStart = TimelineLayout.StartOfBlock(state.SelectedDate, originalBlock, dateTimeProvider.BerlinTimeZone);
        return EvaluatePreview(dragged, col, originalBlock, originalStart, duration) == ValidationReason.Valid
            ? originalBlock : fingerBlock;
    }

    /// <summary>
    /// Preview validity — trả về <see cref="ValidationReason"/> ĐỒNG BỘ 100% chân lý Server
    /// (mirror chế độ AdminOverride của BookingEngine + 03B). THỨ TỰ CHECK khớp chuẩn Server
    /// <c>BookingEngine.ValidateSlot</c>: PastCutoff (L1) → AfterClosingTime (L2) → Cap toàn tiệm
    /// (L4/5/6) → CustomerDoubleBooked (03B) → StaffColumnBusy (client-only, xét CUỐI).
    /// (Golden-hour ca ≥3.5h & chống phân mảnh L7/L8 đã được thả lỏng cho Admin -> không soi ở đây.)
    /// Ưu tiên đúng thứ tự -> khi ô vướng NHIỀU luật, lý do trả về khớp đúng lý do Server sẽ reject.
    /// </summary>
    private ValidationReason EvaluatePreview(AppointmentTimelineDto dragged, StaffColumn col, int block, DateTimeOffset start, TimeSpan duration)
    {
        // (1) LUẬT 1 — quá khứ: chặn kéo về block đã trôi qua khi đang xem hôm nay
        //     (cutoff = block hiện tại, KHÔNG 45p lead time -> lễ tân được xếp sát block hiện tại).
        var now = dateTimeProvider.GetBerlinNow();
        if (state.SelectedDate == DateOnly.FromDateTime(now))
        {
            var nowOffset = new DateTimeOffset(now, dateTimeProvider.BerlinTimeZone.GetUtcOffset(now));
            if (block < TimelineLayout.CutoffBlock(nowOffset)) return ValidationReason.PastCutoff;
        }

        // (2) LUẬT 2 — đủ chỗ trước giờ đóng cửa (đo phút thực, ca 45' không bị chặn oan)
        if (!TimelineLayout.FitsBeforeClose(block, duration)) return ValidationReason.AfterClosingTime;

        // (3) PER-STAFF (mirror ValidateSlot chế độ TargetStaffId): thợ cột đích đủ NĂNG LỰC
        //     (StaffNotCapable) + còn RẢNH trọn khối active (StaffColumnBusy).
        var staffOk = TargetStaffAllows(dragged, col, block);
        if (staffOk != ValidationReason.Valid) return staffOk;

        // (4) HARD CONSTRAINT (Ticket 03B): 1 khách không được có 2 ca chồng giờ dù ở CỘT THỢ KHÁC —
        //     mirror AppointmentService.HasCustomerOverlapAsync (chân lý server) để preview khớp API.
        if (HasCustomerOverlap(dragged, start, duration)) return ValidationReason.CustomerDoubleBooked;

        return ValidationReason.Valid;
    }

    /// <summary>
    /// Trùng lịch cùng 1 khách trên TOÀN SALON (mọi cột thợ) — công thức interval-overlap CHUNG với
    /// <c>IAppointmentRepository.HasCustomerOverlapAsync</c>: <c>start &lt; other.End &amp;&amp; end &gt; other.Start</c>.
    /// Loại chính ca đang kéo (mirror excludeAppointmentId). BỎ QUA CustomerId rỗng (Guid.Empty = khách
    /// không định danh / dữ liệu chưa gắn khách) để không gom nhầm nhiều ca vô danh thành "cùng 1 khách".
    /// </summary>
    private bool HasCustomerOverlap(AppointmentTimelineDto dragged, DateTimeOffset start, TimeSpan duration)
    {
        if (dragged.CustomerId == Guid.Empty) return false;

        var end = start + duration;
        return state.Appointments.Any(a =>
            a.AppointmentId != dragged.AppointmentId &&
            a.CustomerId == dragged.CustomerId &&
            start < a.EndTime && end > a.StartTime);
    }

    /// <summary>
    /// PER-STAFF (mirror <c>BookingEngine.ValidateSlot</c> chế độ <c>TargetStaffId</c>): thợ cột đích phải
    /// (a) đủ NĂNG LỰC cho dịch vụ — cắt cần iscutting, hóa chất cần ischemical -> <see cref="ValidationReason.StaffNotCapable"/>;
    /// (b) còn RẢNH trọn khối active (Service + Styling) trên <see cref="_salonLoad"/> -> <see cref="ValidationReason.StaffColumnBusy"/>.
    /// <see cref="_salonLoad"/> dựng từ CHÍNH <c>BookingEngine.BuildTimelines</c> (kèm materialize ca Warteliste)
    /// nên khớp 100% chân lý server; và tái dùng thẳng <c>BookingEngine.IsBodyFree</c> để không vẽ lại công thức.
    /// Thiếu cache (không ở phiên kéo) -> Valid (để rule khác quyết).
    /// </summary>
    private ValidationReason TargetStaffAllows(AppointmentTimelineDto dragged, StaffColumn col, int block)
    {
        if (_salonLoad is null || _draggedSegment is null) return ValidationReason.Valid;

        var line = _salonLoad.Staff.FirstOrDefault(s => s.StaffId == col.StaffId);
        if (line is null
            || (dragged.IsChemical && !line.IsChemical)
            || (dragged.IsCutting && !line.IsCutting))
            return ValidationReason.StaffNotCapable;

        return BookingEngine.IsBodyFree(line.Busy, block, _draggedSegment)
            ? ValidationReason.Valid
            : ValidationReason.StaffColumnBusy;
    }

    // ==========================================================
    // INSPECTOR CHI TIẾT (cột phải, read-only) — State A (Warteliste) ⇄ State B (Termin-Details)
    // ==========================================================

    /// <summary>
    /// Chọn ca để mở Inspector cột phải. TOGGLE: click LẠI đúng ca đang mở -> đóng về State A
    /// (Warteliste). Click ca KHÁC -> chuyển thẳng sang ca mới, không cần đóng trước.
    /// Cả Grid lẫn Sảnh chờ đều đổ về đây -> một mô hình chọn duy nhất cho toàn màn.
    /// </summary>
    public void ShowDetail(AppointmentTimelineDto appointment)
    {
        state.SelectedAppointment =
            state.SelectedAppointment?.AppointmentId == appointment.AppointmentId
                ? null                 // click lại đúng ca đang mở -> đóng
                : appointment;         // ca mới (hoặc đang đóng) -> mở/chuyển
        state.NotifyStateChanged();
    }

    public void CloseDetail()
    {
        state.SelectedAppointment = null;
        state.NotifyStateChanged();
    }

    public void Dispose()
    {
        // Gỡ token lần tải cuối để không rò rỉ (và hủy query nếu còn đang chạy khi circuit đóng)
        _loadCts?.Cancel();
        _loadCts?.Dispose();
    }
}
