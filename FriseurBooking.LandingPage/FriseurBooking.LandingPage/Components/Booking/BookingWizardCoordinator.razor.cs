using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components;

namespace FriseurBooking.LandingPage.Components.Booking;

public partial class BookingWizardCoordinator : IDisposable
{
    [Inject] protected BookingState State { get; set; } = null!;

    protected override void OnInitialized()
    {
        // Đăng ký lắng nghe sự thay đổi của kho dữ liệu
        State.OnStateChanged += StateHasChanged;
    }

    public void Dispose()
    {
        // Gỡ bỏ lắng nghe khi component bị hủy để tránh memory leak (rò rỉ bộ nhớ)
        State.OnStateChanged -= StateHasChanged;
    }
}