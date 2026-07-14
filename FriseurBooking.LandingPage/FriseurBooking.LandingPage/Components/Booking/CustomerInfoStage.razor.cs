using FluentValidation;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.LandingPage.Common.Helpers;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace FriseurBooking.LandingPage.Components.Booking;

public partial class CustomerInfoStage : IDisposable
{
    [Inject] protected BookingState State { get; set; } = null!;

    [Inject] protected BookingCoordinator Coordinator { get; set; } = null!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;
    [Inject] protected IJSRuntime JS { get; set; } = default!;
    // IsSubmitting/IsSuccess đã được nâng lên BookingState để Master Footer (component cha) đọc chung;
    // ở đây chỉ giữ các trạng thái cục bộ thuần cho màn Success của Stage này.
    protected string? ErrorMessage;
    protected Guid CreatedBookingId;

    private EditContext? _editContext;
    private ValidationMessageStore? _messageStore;
    
    #region TAILWIND CLASS MANAGEMENT

    protected const string text_theme = "text-[#2D362E]";
    protected const string text_theme_muted = "text-[#2D362E]/50";
    protected const string text_theme_light = "text-[#2D362E]/40";
    protected const string border_theme_fade = "border-[#2D362E]/5";

    protected readonly string InputControlClass =
        "w-full px-4 py-3 bg-[#FDFBF7]/60 text-xs rounded-xl border border-[#2D362E]/10 focus:outline-none focus:border-[#2D362E] transition-all duration-200 disabled:opacity-50 disabled:bg-zinc-100 shadow-sm focus:ring-2 focus:ring-[#2D362E]/5";

    protected readonly string SubmitButtonClass =
        "w-full py-3.5 bg-[#2D362E] hover:bg-[#3d4a3f] text-white font-medium text-xs tracking-widest uppercase rounded-full shadow-lg shadow-[#2D362E]/10 transition-all duration-300 flex items-center justify-center space-x-2 disabled:opacity-50 disabled:cursor-not-allowed";

    #endregion

    protected override void OnInitialized()
    {
        // 1. Khởi tạo EditContext bọc quanh State gốc
        _editContext = new EditContext(State);
        
        // 2. Khởi tạo kho lưu trữ lỗi cục bộ cho form
        _messageStore = new ValidationMessageStore(_editContext);

        // 3. Đăng ký sự kiện: Cứ gõ phím đổi dữ liệu ô nào là tự động lôi thằng Validator ra xử ô đó
        _editContext.OnFieldChanged += HandleFieldChanged;
    }

    private void HandleFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        // 1. 🔥 CHÌA KHÓA VÀNG: Xóa sạch BẤT KỲ lỗi nào đang tồn tại trong toàn bộ Form
        // Điều này đảm bảo kho lỗi luôn trống không trước khi kiểm tra lại
        _messageStore?.Clear();

        // 2. Chạy quét lại bộ luật
        var validator = new BookingStateValidator();
        var validationResult = validator.Validate(State);
    
        // Tạo một danh sách tạm để tránh nạp trùng câu chữ trên cùng một ô
        var addedMessages = new HashSet<string>();

        // 2. Duyệt qua danh sách lỗi từ Fluent Validation dội về
        foreach (var error in validationResult.Errors)
        {
            // Thuật toán so khớp chuỗi thông minh anh em mình đã thử nghiệm thành công
            bool isMatch = error.PropertyName == e.FieldIdentifier.FieldName || 
                           error.PropertyName.EndsWith("." + e.FieldIdentifier.FieldName) ||
                           e.FieldIdentifier.FieldName.EndsWith("." + error.PropertyName);

            if (isMatch)
            {
                // Kiểm tra nếu câu thông báo này chưa từng được nạp vào ô này thì mới cho phép Add
                if (!addedMessages.Contains(error.ErrorMessage))
                {
                    // 🎯 ĐẬP THẲNG VÀO CÁI NHÃN MÀ BLAZOR ĐANG ĐÒI HỎI (e.FieldIdentifier)
                    _messageStore?.Add(e.FieldIdentifier, error.ErrorMessage);
                    addedMessages.Add(error.ErrorMessage);
                }
            }
        }

        // 4. Báo hiệu cho EditContext tính toán lại trạng thái hợp lệ của Form
        _editContext?.NotifyValidationStateChanged();
        StateHasChanged();
    }

    // Giải phóng bộ nhớ khi tắt trang để tránh memory leak
    public void Dispose()
    {
        if (_editContext != null)
        {
            _editContext.OnFieldChanged -= HandleFieldChanged;
        }
    }
    protected async Task HandleSubmitAsync()
    {
        if (_editContext is null) return;

        // 1. Xóa lỗi validation cũ
        _messageStore?.Clear();
        _editContext.NotifyValidationStateChanged();

        // 2. Chạy kiểm tra lỗi frontend cục bộ
        if (!_editContext.Validate())
        {
            return;
        }
        State.IsSubmitting = true;
        ErrorMessage = null;
        State.NotifyStateChanged(); // Master Footer hiện spinner + khoá nút

        // Giao quyền submit cho nhạc trưởng và truyền EditContext qua để map lỗi nếu có thất bại
        var result = await Coordinator.ConfirmAndSubmitAsync(_editContext, _messageStore!);

        if (result.IsSuccess)
        {
            CreatedBookingId = result.Value;
            State.IsSuccess = true;
        }
        else if (result.ValidationErrors == null || !result.ValidationErrors.Any())
        {
            // Nếu lỗi ko phải do validation (ví dụ: tiệm cúp điện, sập server...) thì hiện Error chung
            ErrorMessage = result.Message ?? "Etwas schief gelaufen";
        }

        State.IsSubmitting = false;
        State.NotifyStateChanged(); // Master Footer ẩn (khi thành công) hoặc mở khoá nút lại
    }

    private void AddToCalendarAsync()
    {
        throw new NotImplementedException();
    }
    private void TriggerValidation()
    {
        // Ép cái form hiện tại quét lỗi real-time khi gõ phím
        _editContext?.Validate();
    }
    protected async Task CompleteBookingSession()
    {
        // 1. Dọn kho sạch sẽ, đưa CurrentStage về lại 1 để đón khách mới
        State.Reset(); 
        
        // 2. Gọi lệnh JavaScript để đóng Dialog lập tức (Nút "X" tắt hộp thoại)
        await JS.InvokeVoidAsync("eval", "document.getElementById('bookingModal').close();");
        
        // 2. Điều hướng mượt mà về trang chủ mà không bị reload lại toàn bộ trang (Chuẩn SPA)
        Navigation.NavigateTo("/", forceLoad: false); 
    }
}

// Đẻ ra một Class nội bộ (Inner Class) lo việc hứng dữ liệu tạm thời cho View
public class CustomerFormModel
{
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Notes { get; set; }
}

// public class CustomerFormModelValidator : AbstractValidator<CustomerFormModel>
// {
//     public CustomerFormModelValidator()
//     {
//         // Gọi bộ luật gốc của Backend ra làm chuẩn
//         var backendValidator = new CreateBookingRequestValidator();
//
//         // Sử dụng hàm mở rộng tại đây:
//         RuleFor(x => x.FullName)
//             .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.FullName));
//
//         RuleFor(x => x.Phone)
//             .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.Phone));
//
//         RuleFor(x => x.Email)
//             .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.Email));
//     }
// }