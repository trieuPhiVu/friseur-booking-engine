using FluentValidation;
using FriseurBooking.Application.Interfaces;

namespace FriseurBooking.Application.Features.Booking.Queries;

public class GetAvailableSlotsRequestValidator : AbstractValidator<GetAvailableSlotsRequest>
{
    public GetAvailableSlotsRequestValidator(IDateTimeProvider dateTimeProvider)
    {
        // Lấy chính xác ngày hôm nay tại Đức (Europe/Berlin) làm gốc so sánh
        var berlinToday = DateOnly.FromDateTime(dateTimeProvider.GetBerlinNow());
        
        RuleFor(x => x.ServiceId)
            .NotEmpty().WithMessage("ServiceId ist erforderlich.");

        RuleFor(x => x.Date)
            .NotEmpty().WithMessage("Datum ist erforderlich.")
            .GreaterThanOrEqualTo(berlinToday)
            .WithMessage("Das Datum darf nicht in der Vergangenheit liegen.") // Không được chọn ngày quá khứ
            .LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.Today.AddMonths(3)))
            .WithMessage("Nhiều nhất chỉ được đặt lịch trước 3 tháng.");
    }
}