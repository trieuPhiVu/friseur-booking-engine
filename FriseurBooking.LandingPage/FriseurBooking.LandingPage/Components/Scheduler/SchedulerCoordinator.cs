using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;
using FriseurBooking.LandingPage.States;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Người điều phối (Coordinator) của Live Scheduler: cầu nối giữa hòm thư trạng thái
/// (SchedulerState) và tầng nghiệp vụ (IAppointmentService). Chịu trách nhiệm nạp/đổi ngày,
/// làm mới, và bật/tắt popup chi tiết — luôn NotifyStateChanged để UI vẽ lại.
/// </summary>
public class SchedulerCoordinator(
    SchedulerState state,
    IAppointmentService appointmentService,
    IStaffService staffService,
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
