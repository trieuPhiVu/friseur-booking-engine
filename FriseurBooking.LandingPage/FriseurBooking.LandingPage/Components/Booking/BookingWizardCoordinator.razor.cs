using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace FriseurBooking.LandingPage.Components.Booking;

public partial class BookingWizardCoordinator : IDisposable
{
    [Inject] protected BookingState State { get; set; } = null!;
    [Inject] protected BookingCoordinator Coordinator { get; set; } = null!;
    [Inject] protected IJSRuntime JS { get; set; } = null!;

    // Tham chiếu .NET để JS gọi ngược lại khi popup đóng
    private DotNetObjectReference<BookingWizardCoordinator>? _selfRef;

    // Class dùng chung cho nút CTA chính của Master Footer (Weiter / Buchen)
    protected const string PrimaryButtonClass =
        "flex-1 sm:flex-none sm:ml-auto sm:min-w-[220px] px-8 py-3.5 bg-[#2D362E] hover:bg-[#C97A63] text-[#FDFBF7] " +
        "font-bold text-xs tracking-widest uppercase rounded-sm shadow-md shadow-[#2D362E]/10 transition-all duration-300 " +
        "transform active:scale-[0.98] flex items-center justify-center space-x-2 group " +
        "disabled:opacity-60 disabled:cursor-not-allowed";

    // ==========================================================================
    // ĐIỀU HƯỚNG MASTER FOOTER (gom từ các handler mồ côi của 3 Stage con)
    // ==========================================================================

    /// <summary>Nút Zurück: lùi 1 bước (3→2 hoặc 2→1). Thay cho HandleBack của Bước 2 & 3.</summary>
    protected void HandleBack() => Coordinator.MoveBack();

    /// <summary>Bước 1 → 2: chốt dịch vụ đang chọn (thay cho ConfirmAndProceed của Bước 1).</summary>
    protected void ProceedFromServiceSelection()
    {
        if (State.TargetServiceId is { } id && id != Guid.Empty)
        {
            Coordinator.SelectService(id);
        }
    }

    /// <summary>
    /// Bước 2 → 3: quy đổi ngày + giờ đã chọn sang mốc thời gian chuẩn múi giờ Berlin
    /// rồi chốt hạ (thay cho ProceedToStep3 của Bước 2).
    /// </summary>
    protected void ProceedFromDateTime()
    {
        if (string.IsNullOrEmpty(State.SelectedTimeSlot)) return;

        var timeParts = State.SelectedTimeSlot.Split(':');
        int hours = int.Parse(timeParts[0]);
        int minutes = int.Parse(timeParts[1]);

        var localDateTime = new DateTime(State.SelectedDate.Year, State.SelectedDate.Month, State.SelectedDate.Day,
            hours, minutes, 0, DateTimeKind.Unspecified);
        TimeZoneInfo berlinZone = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        DateTimeOffset finalBookingTime = new DateTimeOffset(localDateTime, berlinZone.GetUtcOffset(localDateTime));

        Coordinator.SelectDateTime(finalBookingTime, State.SelectedTimeSlot);
    }

    /// <summary>
    /// Bước 3: kích hoạt nút submit ẩn nằm trong &lt;EditForm&gt; của CustomerInfoStage
    /// để giữ nguyên cơ chế Validate + OnValidSubmit của form.
    /// </summary>
    protected async Task SubmitCustomerFormAsync()
    {
        if (State.IsSubmitting) return;
        await JS.InvokeVoidAsync("eval", "document.getElementById('customer-form-submit').click()");
    }

    protected override void OnInitialized()
    {
        // Đăng ký lắng nghe sự thay đổi của kho dữ liệu
        State.OnStateChanged += StateHasChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // Gắn listener (đóng khi bấm nền, mở khóa cuộn, reset) cho <dialog id="bookingModal">
            _selfRef = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("registerBookingDialog", _selfRef);
        }
    }

    /// <summary>
    /// JS gọi khi người dùng đóng popup (nút ✕, phím Esc, bấm nền) → reset wizard về bước 1
    /// để lần mở sau bắt đầu lại từ đầu.
    /// </summary>
    [JSInvokable]
    public void OnDialogClosed()
    {
        State.Reset();
    }

    public void Dispose()
    {
        // Gỡ bỏ lắng nghe khi component bị hủy để tránh memory leak (rò rỉ bộ nhớ)
        State.OnStateChanged -= StateHasChanged;
        _selfRef?.Dispose();
    }
}