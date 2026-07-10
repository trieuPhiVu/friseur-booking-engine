using FriseurBooking.Application.DTOs;
using FriseurBooking.Domain.Results;
using FriseurBooking.LandingPage.Components.Booking;

namespace FriseurBooking.LandingPage.States;

public class BookingState
{
    // ==========================================
    // 1. TRẠNG THÁI LUỒNG DI CHUYỂN (NAVIGATION)
    // ==========================================
    public int CurrentStage { get; private set; } = 1;

    // ==========================================
    // 2. KHO LƯU TRỮ DỮ LIỆU TỪ API CATALOG (BƯỚC 1)
    // ==========================================
    // Nơi trú ẩn của danh sách dịch vụ sau khi bốc từ IPublicCatalogService qua Coordinator
    public Result<IReadOnlyList<PublicServiceDto>>? ServiceResult { get; set; }
    public List<string> UniqueCategories { get; set; } = [];
    public string ActiveCategory { get; set; } = string.Empty;
    public Guid? TargetServiceId { get; set; }

    // BƯỚC 2: DỮ LIỆU NGÀY GIỜ (Bảo toàn trạng thái xem lịch)
    public DateTime SelectedDate { get; set; } = DateTime.Today;
    public string? SelectedTimeSlot { get; set; }
    public DateTime CurrentMonth { get; set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public List<string> RealTimeSlots { get; set; } = [];
    public bool IsLoadingSlots { get; set; } = false;
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? TargetDateTime { get; set; }

    // BƯỚC 3: THÔNG TIN KHÁCH
    public CustomerFormModel CustomerForm { get; set; } = new();

    // ==========================================
    // 4. CƠ CHẾ ĐỒNG BỘ GIAO DIỆN
    // ==========================================
    public event Action? OnStateChanged;

    public void SetStage(int stage)
    {
        if (stage is >= 1 and <= 3)
        {
            CurrentStage = stage;
            NotifyStateChanged();
        }
    }
    
    public void NotifyStateChanged() => OnStateChanged?.Invoke();

    /// <summary>
    /// Chỉ gọi khi đã hoàn thành đặt lịch hoặc muốn xóa hết làm lại từ đầu
    /// </summary>
    public void Reset()
    {
        CurrentStage = 1;
        TargetServiceId = null;
        SelectedDate = DateTime.Today;
        SelectedTimeSlot = null;
        CurrentMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        RealTimeSlots.Clear();
        IsLoadingSlots = false;
        ErrorMessage = null;
        TargetDateTime = null;
        CustomerForm = new();
        NotifyStateChanged();
    }
}