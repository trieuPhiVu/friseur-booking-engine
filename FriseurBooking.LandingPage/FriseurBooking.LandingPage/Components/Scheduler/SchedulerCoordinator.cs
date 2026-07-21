using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Results;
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
    IHubContext<SchedulerHub> schedulerHub,
    IDateTimeProvider dateTimeProvider) : IDisposable
{
    // Token của LẦN TẢI đang bay dở. Mỗi lần Load mới sẽ hủy token này -> chống race
    // "đổi ngày liên tục": query của ngày bấm trước bị hủy, không còn cơ chèn đè kết quả ngày mới.
    private CancellationTokenSource? _loadCts;

    /// <summary>Khởi động lần đầu: ghim ngày về "hôm nay" giờ Berlin rồi nạp Timeline.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        state.SelectedDate = DateOnly.FromDateTime(dateTimeProvider.GetBerlinNow());
        await LoadAsync(cancellationToken);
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

        EndDrag();   // dọn ghost/preview + nhả cache; Appointments do ReassignAsync cập nhật lạc quan.

        if (!valid) return Task.CompletedTask;   // client tự chặn (viền đỏ) -> không ghi, khối đứng yên
        return ReassignAsync(appointmentId, col.StaffId, newStart);
    }

    /// <summary>
    /// Kéo-thả gán thợ + tịnh tiến ca (Ticket 02d), theo lối LẠC QUAN:
    ///  1. Vá <see cref="SchedulerState.Appointments"/> tại chỗ (đổi StaffId + tịnh tiến 3 pha) -> khối hiện tức thì.
    ///  2. Gọi backend chân lý (Serializable tx, re-validate 8 tầng luật) — <see cref="IAppointmentService.ReassignAndRescheduleAsync"/>.
    ///  3. Server từ chối -> SNAP-BACK: khôi phục ảnh chụp cũ + hiện lý do lỗi.
    ///  4. Server OK -> broadcast SignalR cho các máy khác tự nạp lại.
    /// Self-echo (máy này cũng nhận broadcast) là idempotent: LoadAsync nạp lại đúng bản DB vừa ghi.
    /// </summary>
    public async Task ReassignAsync(Guid appointmentId, Guid staffId, DateTimeOffset newStartTime,
        CancellationToken cancellationToken = default)
    {
        // ẢNH CHỤP để revert: gán lại tham chiếu list cũ là đủ (list bất biến, luôn tạo mới khi mutate).
        var snapshot = state.Appointments;
        var current = snapshot.FirstOrDefault(a => a.AppointmentId == appointmentId);
        if (current is null) return;   // ca đã biến mất (máy khác vừa đổi) -> không có gì để kéo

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
            return;
        }

        // (4) OK -> báo các máy khác. Nuốt lỗi kênh live: ghi DB đã xong, không được làm hỏng kết quả.
        await BroadcastAppointmentsChangedAsync(newStartTime);
    }

    /// <summary>
    /// Bắn tín hiệu "có ca đổi" kèm ngày (giờ Berlin) tới mọi màn Live-Dispatch đang mở
    /// (tái dùng contract của BookingCoordinator: string "yyyy-MM-dd" trên AppointmentsChanged).
    /// </summary>
    private async Task BroadcastAppointmentsChangedAsync(DateTimeOffset newStartTime)
    {
        try
        {
            var berlinTime = TimeZoneInfo.ConvertTime(newStartTime, dateTimeProvider.BerlinTimeZone);
            var changedDate = DateOnly.FromDateTime(berlinTime.DateTime).ToString("yyyy-MM-dd");
            await schedulerHub.Clients.All.SendAsync(SchedulerHub.AppointmentsChanged, changedDate);
        }
        catch
        {
            // Bỏ qua: ca đã ghi xong, chỉ mất cập nhật tức thời (các máy còn nút ⟳).
        }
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

        // (3) LUẬT 4/5/6 — cap TOÀN TIỆM: lane cắt (1) + lane hóa chất (MaxParallelSlots) + pool sấy (3).
        var capacity = SalonCapacityAllows(dragged, block);
        if (capacity != ValidationReason.Valid) return capacity;

        // (4) HARD CONSTRAINT (Ticket 03B): 1 khách không được có 2 ca chồng giờ dù ở CỘT THỢ KHÁC —
        //     mirror AppointmentService.HasCustomerOverlapAsync (chân lý server) để preview khớp API.
        if (HasCustomerOverlap(dragged, start, duration)) return ValidationReason.CustomerDoubleBooked;

        // (5) CLIENT-ONLY — không va chạm ca khác cùng CỘT đích (LOẠI CHÍNH NÓ, mirror excludeAppointmentId).
        //     Server chỉ đếm pool toàn tiệm nên không có luật này -> xét CUỐI cùng.
        if (!IsSlotFree(dragged, col, start, duration)) return ValidationReason.StaffColumnBusy;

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
    /// Ô trên cột thợ có trống cho ca đang kéo không (LOẠI chính nó)? NHẬN-PHA (Ticket 04A):
    /// chỉ tính đụng ở PHA ACTIVE (Service/Styling) — pha Ủ [ServiceEnd,WaitingEnd] coi là RẢNH cả hai phía,
    /// mirror BookingEngine.BuildTimelines. Nhờ đó ca ngắn lồng gọn vào pha Ủ của ca hóa chất KHÔNG bị
    /// chặn oan StaffColumnBusy (trước đây so full-interval nên đỏ, lệch chân lý Server).
    /// Phân rã 3 pha của ca kéo tịnh tiến theo <paramref name="start"/> (giữ nguyên độ dài từng pha).
    /// </summary>
    private static bool IsSlotFree(AppointmentTimelineDto dragged, StaffColumn col, DateTimeOffset start, TimeSpan duration)
    {
        var draggedActive = TimelineLayout.ActiveSegments(
            start,
            start + (dragged.ServiceEnd - dragged.StartTime),
            start + (dragged.WaitingEnd - dragged.StartTime),
            start + duration);

        return !col.Items.Any(a =>
            a.AppointmentId != dragged.AppointmentId &&
            TimelineLayout.ActiveSegmentsCollide(draggedActive, TimelineLayout.ActiveSegments(a)));
    }

    /// <summary>
    /// Cap TOÀN TIỆM cho ca đặt tại <paramref name="startBlock"/> — COPY nguyên LUẬT 4/5/6 của
    /// <c>BookingEngine.ValidateSlot</c> lên tải in-memory (<see cref="_salonLoad"/> dựng ở BeginDrag),
    /// trả về ĐÚNG <see cref="ValidationReason"/> mà Server sẽ trả:
    ///  • Pha Service: lane hóa chất &lt; MaxParallelSlots (ChemicalLaneFull); lane cắt &lt; 1 (CuttingLaneFull, chỉ Anh Chủ).
    ///  • Pha Styling: pool thợ &lt; TotalStaffOnShift (3) (StaffPoolFull).
    ///  • Pha tràn qua giờ đóng cửa -> AfterClosingTime (mirror nẹp khiên đoản mạch của ValidateSlot).
    /// Thiếu cache (không ở phiên kéo) -> Valid (để rule khác quyết).
    /// </summary>
    private ValidationReason SalonCapacityAllows(AppointmentTimelineDto dragged, int startBlock)
    {
        if (_salonLoad is null || _draggedSegment is null) return ValidationReason.Valid;

        var seg = _draggedSegment;

        // LUẬT 4 & 5 — pha Service (kỹ thuật/vào thuốc/cắt)
        for (var s = 0; s < seg.ServiceBlocks; s++)
        {
            var idx = startBlock + s;
            if (idx < 0 || idx >= TimelineLayout.TotalBlocks) return ValidationReason.AfterClosingTime;
            if (dragged.IsChemical && _salonLoad.ChemicalTimeLine[idx] >= dragged.MaxParallelSlots)
                return ValidationReason.ChemicalLaneFull;
            if (dragged.IsCutting && _salonLoad.CuttingTimeLine[idx] >= 1)
                return ValidationReason.CuttingLaneFull;
        }

        // LUẬT 6 — pha Styling (sấy/hoàn thiện) tiêu tốn 1 đầu người trong pool 3 thợ
        var stylingStart = startBlock + seg.ServiceBlocks + seg.WaitingBlocks;
        for (var st = 0; st < seg.StylingBlocks; st++)
        {
            var idx = stylingStart + st;
            if (idx < 0 || idx >= TimelineLayout.TotalBlocks) return ValidationReason.AfterClosingTime;
            if (_salonLoad.StaffTimeLine[idx] >= SalonConfigConstants.TotalStaffOnShift)
                return ValidationReason.StaffPoolFull;
        }

        return ValidationReason.Valid;
    }

    // ==========================================================
    // POPUP CHI TIẾT (read-only)
    // ==========================================================
    public void ShowDetail(AppointmentTimelineDto appointment)
    {
        state.SelectedAppointment = appointment;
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
