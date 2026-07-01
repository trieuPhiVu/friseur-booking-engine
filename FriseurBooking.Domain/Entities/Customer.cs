using System.Text.RegularExpressions;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Entities;

public partial class Customer
{
    [GeneratedRegex(@"^\+49[1-9]\d{5,11}$")]
    private static partial Regex NormalizedPhoneFormatRegex();
    
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailFormatRegex();
    public Guid Id { get; private set; } 
    public string FullName { get; private set; }
    public string Phone { get; private set; }
    public string? Email { get; private set; }
    private int NoShowCount  { get; set; }
    public DateTime CreatedAt { get; private set; }
    
    private Customer(Guid id, string fullName, string phone, string? email, int noShowCount, DateTime createdAt)
    {
        Id = id;
        FullName = fullName;
        Phone = phone;
        Email = email;
        NoShowCount = noShowCount;
        CreatedAt = createdAt;
    }
    
    // --- FACTORY METHOD: Chốt chặn gác cổng Domain ---
    public static Result<Customer> Create(
        Guid id,
        string fullName,
        string phone,
        string? email,
        int noShowCount = 0)
    {
        // 1. Phòng thủ tên rác
        if (string.IsNullOrWhiteSpace(fullName))
            return Result<Customer>.Failure(CustomerErrors.InvalidName);

        if (fullName.Trim().Length < 2)
            return Result<Customer>.Failure(CustomerErrors.NameTooShort);

        // 2. Phòng thủ số điện thoại (Bước này số điện thoại đã được Validator kiểm tra thô)
        if (string.IsNullOrWhiteSpace(phone) || !NormalizedPhoneFormatRegex().IsMatch(phone))
            return Result<Customer>.Failure(CustomerErrors.InvalidPhone);

        if (!string.IsNullOrWhiteSpace(email))
        {
            email = email.Trim().ToLower();

            // Quét bằng Compiled Regex: Phải có chữ, có @, có domain và có dấu chấm .
            if (!EmailFormatRegex().IsMatch(email)) 
                return Result<Customer>.Failure(CustomerErrors.InvalidEmail);
        }
        
        // 3. Phòng thủ logic dữ liệu phạt
        if (noShowCount < 0)
            return Result<Customer>.Failure(CustomerErrors.InvalidNoShowCount);

        // Nặn đối tượng an toàn khi mọi cửa ải đều qua
        var customer = new Customer(
            id == Guid.Empty ? Guid.NewGuid() : id,
            fullName.Trim(),
            phone.Trim(), 
            email,
            noShowCount,
            DateTime.UtcNow
        );

        return Result<Customer>.Success(customer);
    }

    // --- DOMAIN BEHAVIORS (Nghiệp vụ thực chiến của tiệm anh Hưng) ---
    
    /// <summary>
    /// Khi khách bùng lịch không đến, Admin bấm nút phạt, hệ thống tự tăng số lần NoShow lên 1.
    /// </summary>
    public void RecordNoShow()
    {
        NoShowCount++;
    }

    /// <summary>
    /// Kiểm tra xem khách hàng này có nằm trong danh sách đen (Blacklist) của tiệm hay không.
    /// Ví dụ: Bùng quá 3 lần là anh Hưng có quyền từ chối phục vụ tự động ở API 3.
    /// </summary>
    public bool IsBlacklisted()
    {
        return NoShowCount >= 3;
    }
}