using System.Security.Cryptography;
using System.Text;

namespace FriseurBooking.Application.Common.Auth;

/// <summary>
/// (Ticket 11B) Kiểm mã quầy — 1 passcode chung cho iPad lễ tân. So khớp bằng HASH SHA-256 + so sánh
/// HẰNG-THỜI-GIAN (<see cref="CryptographicOperations.FixedTimeEquals"/>, chống timing attack), KHÔNG giữ
/// plaintext quanh quẩn. Passcode nguồn đọc từ config Auth:CounterPasscode (override env Auth__CounterPasscode)
/// — không hard-code trong repo.
/// Pure + không I/O -> unit-test thẳng. Chưa cấu hình passcode -> mọi lần Verify đều false (khoá kín mặc định).
/// </summary>
public sealed class CounterPasscodeVerifier
{
    private readonly byte[] _expectedHash;
    private readonly bool _configured;

    public CounterPasscodeVerifier(string? configuredPasscode)
    {
        _configured = !string.IsNullOrEmpty(configuredPasscode);
        _expectedHash = _configured ? Hash(configuredPasscode!) : [];
    }

    /// <summary>true CHỈ KHI đã cấu hình passcode và mã nhập khớp (hash bằng nhau).</summary>
    public bool Verify(string? attempt)
    {
        if (!_configured || string.IsNullOrEmpty(attempt)) return false;
        return CryptographicOperations.FixedTimeEquals(Hash(attempt), _expectedHash);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
