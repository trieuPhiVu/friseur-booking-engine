using FriseurBooking.Application.DTOs;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Results;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components;

namespace FriseurBooking.LandingPage.Components.Booking;

public partial class ServiceSelectionStage
{
    [Inject] protected BookingState State { get; set; } = null!;
    [Inject] protected BookingCoordinator Coordinator { get; set; } = null!;

    // Biến này chỉ dùng để bind tạm thời trạng thái click lún trên UI hiện tại
    protected Guid CurrentSelectedId = Guid.Empty;
    
    #region TOÀN BỘ QUẢN LÝ TAILWIND CLASS Ở ĐÂY

        // 1. Quản lý màu sắc cốt lõi (Nếu đổi màu tiệm, chỉ cần đổi mã HEX tại đây)
        protected const string raw_theme_color = "[#2D362E]";
        
        protected const string text_theme       = "text-[#2D362E]";
        protected const string text_theme_muted = "text-[#2D362E]/50";
        protected const string text_theme_light = "text-[#2D362E]/40";
        protected const string text_accent_hover = "group-hover:text-[#C2B29E]";
        protected const string border_theme_fade = "border-[#2D362E]/5";

        // 2. Class cấu hình cho hai trạng thái của Thẻ Dịch vụ (Option 1 - Hiệu ứng lún)
        protected const string CardSelectedClass = 
            "bg-[#2D362E]/[0.02] border-[#2D362E] scale-[0.99] shadow-inner";

        protected const string CardNormalClass = 
            "bg-white border-[#2D362E]/5 shadow-[0_4px_20px_rgba(45,54,46,0.02)] " +
            "hover:border-[#2D362E]/20 hover:-translate-y-0.5 hover:shadow-[0_8px_30px_rgba(45,54,46,0.06)]";

        // 3. Class cấu hình cho Thanh Thông Báo Nổi (Sticky Bottom Bar)
        protected readonly string StickyBarClass = 
            $"fixed bottom-4 left-4 right-4 md:left-1/2 md:right-auto md:-translate-x-1/2 md:w-full md:max-w-4xl " +
            $"bg-[#FDFBF7]/95 text-[#2D362E] shadow-[0_10px_40px_rgba(45,54,46,0.12)] border border-[#2D362E]/10 " +
            $"z-50 backdrop-blur-md rounded-3xl animate-in fade-in slide-in-from-bottom-6 duration-500 ease-out py-4 px-6";

        // 4. Class cấu hình cho Nút Bấm Chuyển Bước Cực Sang
        protected readonly string NavButtonClass = 
            $"w-full sm:w-auto px-8 py-3 bg-[#2D362E] hover:bg-[#3d4a3f] text-[#FDFBF7] " +
            $"font-medium text-xs tracking-widest uppercase rounded-full shadow-md shadow-[#2D362E]/10 " +
            $"transition-all duration-300 transform hover:-translate-y-0.5 active:translate-y-0 " +
            $"active:scale-98 flex items-center justify-center space-x-2 group whitespace-nowrap";

        #endregion

    // Hàm Property rút gọn để lấy dịch vụ đang chọn
    protected PublicServiceDto? SelectedService => State.ServiceResult?.Value?.FirstOrDefault(x => x.Id == CurrentSelectedId);

    protected override async Task OnInitializedAsync()
    {
        await Coordinator.LoadAvailableServicesAsync();

        // Khôi phục lại trạng thái nếu user từ bước 2 bấm back về bước 1
        if (State.TargetServiceId.HasValue)
        {
            CurrentSelectedId = State.TargetServiceId.Value;
        }
    }

    protected void ChangeCategory(string catName)
    {
        State.ActiveCategory = catName;
        CurrentSelectedId = Guid.Empty; // Xóa bóng ma chọn nhầm dịch vụ ở tab cũ
        State.NotifyStateChanged();     // Bắn tín hiệu làm tươi giao diện
    }
    protected void SelectService(Guid id)
    {
        CurrentSelectedId = (CurrentSelectedId == id) ? Guid.Empty : id;
    }

    protected async Task ConfirmAndProceed()
    {
        if (CurrentSelectedId != Guid.Empty)
        {
            Coordinator.SelectService(CurrentSelectedId);
        }
    }
}