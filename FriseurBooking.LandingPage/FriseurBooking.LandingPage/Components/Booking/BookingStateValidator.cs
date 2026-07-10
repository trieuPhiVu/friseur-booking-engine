using FluentValidation;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.LandingPage.Common.Helpers;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Components.Forms;

namespace FriseurBooking.LandingPage.Components.Booking;

public class BookingStateValidator : AbstractValidator<BookingState>
{
    public BookingStateValidator() // 👈 Trở về hàm khởi tạo không tham số để DI Container không bị crash
    {
        var backendValidator = new CreateBookingRequestValidator();

        RuleFor(x => x.CustomerForm.FullName)
            .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.FullName));

        RuleFor(x => x.CustomerForm.Phone)
            .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.Phone));

        RuleFor(x => x.CustomerForm.Email)
            .CopyRulesFrom(backendValidator, nameof(CreateBookingRequest.Email));
    }
}