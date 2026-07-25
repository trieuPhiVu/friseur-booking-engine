using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Results;
using FriseurBooking.LandingPage.Hubs;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.SignalR;

namespace FriseurBooking.LandingPage.Components.Booking;

public class BookingCoordinator(
    BookingState bookingState,
    IBookingService bookingService,
    IPublicCatalogService publicCatalogService,
    IHubContext<SchedulerHub> schedulerHub,
    IDateTimeProvider dateTimeProvider)
{
    private readonly BookingState _bookingState = bookingState;
    private readonly IBookingService _bookingService = bookingService;
    private readonly IPublicCatalogService _publicCatalogService = publicCatalogService;
    private readonly IHubContext<SchedulerHub> _schedulerHub = schedulerHub;
    private readonly IDateTimeProvider _dateTimeProvider = dateTimeProvider;

    /// <summary>
    /// Bước 1: Gọi API lấy danh sách dịch vụ và đổ vào kho dữ liệu tối cao
    /// </summary>
    public async Task LoadAvailableServicesAsync()
    {
        // Nếu trong kho đã có data rồi thì khỏi gọi lại mất công tốn tải server
        if (_bookingState.ServiceResult != null) return;

        var result = await _publicCatalogService.GetAvailableServicesAsync();
        _bookingState.ServiceResult = result;

        if (result is { IsSuccess: true, Value: not null } && result.Value.Any())
        {
            _bookingState.UniqueCategories = result.Value.Select(x => x.CategoryName).Distinct().ToList();

            // Nếu chưa có tab nào được active thì chọn cái đầu tiên, còn quay xe về thì giữ nguyên tab cũ
            if (string.IsNullOrEmpty(_bookingState.ActiveCategory))
            {
                _bookingState.ActiveCategory = _bookingState.UniqueCategories.FirstOrDefault() ?? "";
            }
        }

        _bookingState.NotifyStateChanged();
    }

    public async Task FetchAvailableSlotsAsync()
    {
        if (!_bookingState.TargetServiceId.HasValue)
        {
            _bookingState.ErrorMessage = "Hiện tại chưa nhận được thông tin dịch vụ từ Bước 1!";
            return;
        }

        _bookingState.IsLoadingSlots = true;
        _bookingState.ErrorMessage = null;
        _bookingState.RealTimeSlots.Clear();
        _bookingState.NotifyStateChanged();

        var request = new GetAvailableSlotsRequest
        {
            ServiceId = _bookingState.TargetServiceId.Value,
            Date = DateOnly.FromDateTime(_bookingState.SelectedDate)
        };

        var result = await _bookingService.GetAvailableSlotsAsync(request);

        if (result.IsSuccess && result.Value?.AvailableSlots != null)
        {
            _bookingState.RealTimeSlots = result.Value.AvailableSlots.ToList();
        }
        else
        {
            _bookingState.ErrorMessage = result.ErrorInfo?.Description ?? "Lỗi không thể tải lịch trống.";
        }

        _bookingState.IsLoadingSlots = false;
        _bookingState.NotifyStateChanged();
    }
    
    /// <summary>
    /// Bước 1 -> Bước 2: Chọn dịch vụ xong thì nhảy sang chọn ngày giờ
    /// </summary>
    public void SelectService(Guid serviceId)
    {
        _bookingState.TargetServiceId = serviceId;

        // Mỗi lần chọn lại dịch vụ mới, ta chủ động xoá giờ cũ để tránh râu ông nọ cắm cằm bà kia
        _bookingState.SelectedTimeSlot = null;
        _bookingState.TargetDateTime = null;

        _bookingState.SetStage(2);
    }

    /// <summary>
    /// Bước 2 -> Bước 3: Chốt ngày giờ xong thì nhảy sang điền thông tin
    /// </summary>
    public void SelectDateTime(DateTimeOffset finalBookingTime, string timeSlot)
    {
        _bookingState.SelectedTimeSlot = timeSlot;
        _bookingState.TargetDateTime = finalBookingTime;

        _bookingState.SetStage(3);
    }

    /// <summary>
    /// Nút Quay Lại (Zurück): Giúp tịnh tiến lùi từ 3 -> 2 hoặc 2 -> 1
    /// </summary>
    public void MoveBack()
    {
        if (_bookingState.CurrentStage > 1)
        {
            _bookingState.SetStage(_bookingState.CurrentStage - 1);
        }
    }
    
    /// <summary>
    /// Chốt hạ đặt lịch: Gửi request lên Backend và xử lý map lỗi Validation ngược vào UI nếu có
    /// </summary>
    public async Task<Result<Guid>> ConfirmAndSubmitAsync(EditContext editContext, ValidationMessageStore messageStore)
    {
        if (!_bookingState.TargetServiceId.HasValue || !_bookingState.TargetDateTime.HasValue)
        {
            return Result<Guid>.Failure(Error.ValidationError);
        }

        var request = new CreateBookingRequest
        {
            ServiceId = _bookingState.TargetServiceId.Value,
            StartTime = _bookingState.TargetDateTime.Value,
            FullName = _bookingState.CustomerForm.FullName,
            Phone = _bookingState.CustomerForm.Phone,
            Email = _bookingState.CustomerForm.Email,
            Notes = _bookingState.CustomerForm.Notes
        };

        var result = await _bookingService.CreateBookingAsync(request);

        // Nếu Backend trả về lỗi Validation (ví dụ: Email trùng, định dạng số điện thoại sai chuẩn Đức...)
        if (!result.IsSuccess && result.ValidationErrors != null && result.ValidationErrors.Any())
        {
            foreach (var err in result.ValidationErrors)
            {
                // Tìm đúng cái trường dữ liệu trong kho đang bị lỗi trên Server
                var fieldIdentifier = new FieldIdentifier(_bookingState.CustomerForm, err.PropertyName);
                messageStore.Add(fieldIdentifier, err.ErrorMessage);
            }
            
            // Báo cho EditContext biết để chuyển đỏ viền ô input và hiện thông báo lỗi
            editContext.NotifyValidationStateChanged();
        }

        // Đặt lịch thành công -> đẩy tín hiệu SignalR cho màn Live-Dispatch tự nạp lại đúng ngày vừa có ca mới.
        if (result.IsSuccess)
        {
            await BroadcastAppointmentsChangedAsync(request.StartTime);
        }

        return result;
    }

    /// <summary>
    /// Bắn tín hiệu "có ca đổi" kèm ngày (giờ Berlin) tới mọi màn Live-Dispatch đang mở.
    /// Quy đổi mốc đặt về múi giờ Berlin rồi lấy DateOnly để trùng khớp với ngày lễ tân đang xem.
    /// Nuốt lỗi: hỏng kênh live KHÔNG được làm hỏng kết quả đặt lịch đã thành công.
    /// </summary>
    private async Task BroadcastAppointmentsChangedAsync(DateTimeOffset startTime)
    {
        try
        {
            var berlinTime = TimeZoneInfo.ConvertTime(startTime, _dateTimeProvider.BerlinTimeZone);
            var changedDate = DateOnly.FromDateTime(berlinTime.DateTime).ToString("yyyy-MM-dd");
            // originId rỗng = nguồn NGOÀI màn Live-Dispatch (khách tự đặt online) -> mọi màn đều kêu chuông.
            await _schedulerHub.Clients.All.SendAsync(
                SchedulerHub.AppointmentsChanged, changedDate, SchedulerHub.ExternalOrigin);
        }
        catch
        {
            // Bỏ qua: booking đã chốt xong, chỉ là mất cập nhật tức thời (lễ tân còn nút ⟳).
        }
    }
}