using FluentValidation;

namespace FriseurBooking.Application.Features.Booking.Queries;

public abstract class GetAvailableSlotsRequestValidator : AbstractValidator<GetAvailableSlotsRequest>
{
    protected GetAvailableSlotsRequestValidator()
    {
        RuleFor(x => x.ServiceId)
            .NotEmpty().WithMessage("ServiceId ist erforderlich.");

        RuleFor(x => x.Date)
            .NotEmpty().WithMessage("Datum ist erforderlich.")
            .GreaterThanOrEqualTo(DateOnly.FromDateTime(DateTime.Today))
            .WithMessage("Das Datum darf nicht in der Vergangenheit liegen.") // Không được chọn ngày quá khứ
            .LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.Today.AddMonths(3)))
            .WithMessage("Nhiều nhất chỉ được đặt lịch trước 3 tháng.");
    }
}