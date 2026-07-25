using FluentAssertions;
using FriseurBooking.Application.Common.Auth;

namespace FriseurBooking.Tests.Auth;

/// <summary>(Ticket 11B) Kiểm mã quầy — hash-compare đúng/sai + trạng thái chưa cấu hình.</summary>
public class CounterPasscodeVerifierTests
{
    [Fact]
    public void Verify_DungPasscode_TraVeTrue()
    {
        var sut = new CounterPasscodeVerifier("salon2024");
        sut.Verify("salon2024").Should().BeTrue();
    }

    [Theory]
    [InlineData("salon2025")]   // sai mã
    [InlineData("SALON2024")]   // phân biệt HOA/thường
    [InlineData(" salon2024")]  // dư khoảng trắng
    [InlineData("")]
    [InlineData(null)]
    public void Verify_SaiHoacRong_TraVeFalse(string? attempt)
    {
        var sut = new CounterPasscodeVerifier("salon2024");
        sut.Verify(attempt).Should().BeFalse();
    }

    [Fact]
    public void Verify_ChuaCauHinhPasscode_LuonFalse()
    {
        // Chưa cấu hình (null/rỗng) -> khoá kín mặc định, mọi lần thử đều trượt (kể cả rỗng).
        new CounterPasscodeVerifier(null).Verify("salon2024").Should().BeFalse();
        new CounterPasscodeVerifier("").Verify("").Should().BeFalse();
    }
}
