using System.Text.RegularExpressions;

namespace FriseurBooking.Application.Common.Helpers;

public static class PhoneHelper
{
    // Regex quét sạch tất cả các ký tự không phải là số và dấu cộng (+)
    private static readonly Regex CleanRegex = new(@"[^\d+]", RegexOptions.Compiled);

    public static string NormalizeGermanPhone(string rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return string.Empty; 

        string cleaned = CleanRegex.Replace(rawPhone, ""); 

        return cleaned switch 
        { 
            _ when cleaned.StartsWith("0049") => "+" + cleaned[2..], 
            _ when cleaned.StartsWith('0')    => "+49" + cleaned[1..], 
            _ when cleaned.StartsWith("+49")  => cleaned, 
            _                                 => "+49" + cleaned // Chỉ còn trường hợp gõ thiếu (Vd: "176...")
        };
    }
}