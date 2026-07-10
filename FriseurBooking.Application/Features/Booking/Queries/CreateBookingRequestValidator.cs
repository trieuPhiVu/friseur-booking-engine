using System.Text.RegularExpressions;
using FluentValidation;

namespace FriseurBooking.Application.Features.Booking.Queries;

public partial class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    // Biên dịch sẵn Regex lúc build app để đạt tốc độ tối đa
    [GeneratedRegex(@"[\s\-\/]+")]
    private static partial Regex CleanPhoneRegex();

    [GeneratedRegex(@"^(0049|\+49|0)[1-9]\d{5,11}$")]
    private static partial Regex GermanPhoneFormatRegex();

    [GeneratedRegex(@"^(0049|\+49|0)")]
    private static partial Regex StripPrefixRegex();

    [GeneratedRegex(@"(\d)\1{4,}")]
    private static partial Regex RepeatedDigitsRegex();

    [GeneratedRegex(@"^(15|16|17|19)")]
    private static partial Regex ValidGermanMobileRegex();
    
    public CreateBookingRequestValidator()
    {
        RuleFor(x=>x.ServiceId)
            .NotEmpty().WithMessage("Bitte wählen Sie eine Dienstleistung aus.");

        RuleFor(x => x.StartTime)
            .NotEmpty().WithMessage("Bitte wählen Sie eine Uhrzeit für Ihren Termin.")
            .Must(startTime => startTime >= DateTimeOffset.UtcNow.AddMinutes(45))
            .WithMessage("Termine müssen mindestens 45 Minuten im Voraus gebucht werden.");

        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Der Name darf nicht leer sein.")
            .MaximumLength(100).WithMessage("Der Name darf maximal 100 Zeichen lang sein.");

        // Kiểm tra định dạng thô của số điện thoại Đức (Chấp nhận gõ thoáng, gõ 0049, khoảng trắng)
        RuleFor(x => x.Phone)
            .Cascade(CascadeMode.Stop) // 🎯 THẦN CHÚ NGẮT MẠCH: Thằng này tạch là nghỉ quét mấy thằng sau!
            .NotEmpty().WithMessage("Die Telefonnummer ist erforderlich.")
            .Must(BeAValidPhoneThroughput).WithMessage("Bitte geben Sie eine gültige deutsche Telefonnummer ein.");
            
        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("Die E-Mail-Adresse ist ungültig.")
            .When(x => !string.IsNullOrEmpty(x.Email));
    }
    /// <summary>
    /// Bộ lọc thô gác cổng: Đảm bảo là số điện thoại Đức hợp lệ trước khi đưa vào Service chuyển đôi về +49
    /// </summary>
    private bool BeAValidPhoneThroughput(string phone)
    {
        if (string.IsNullOrEmpty(phone)) return false;
        
        // 1. Dọn dẹp rác ký tự
        var cleaned = CleanPhoneRegex().Replace(phone, "");
        
        // 2. Ép biên độ độ dài
        if (!GermanPhoneFormatRegex().IsMatch(cleaned)) return false;

        // 3. Bốc lõi số
        string coreNumber = StripPrefixRegex().Replace(cleaned, "");

        // 4. Chống spam lặp số
        if (RepeatedDigitsRegex().IsMatch(coreNumber)) return false; 

        // 5. Chống spam chuỗi số tiến/lùi
        if ("1234567890987654321".Contains(coreNumber.Substring(0, Math.Min(6, coreNumber.Length)))) 
        {
            return false;
        }

        // 6. Thanh trừng số di động fake
        if (coreNumber.StartsWith('1') && !ValidGermanMobileRegex().IsMatch(coreNumber)) 
        {
            return false;
        }

        return true;
    }
}