using FluentAssertions;
using FriseurBooking.Application.Common.Helpers;

namespace FriseurBooking.Tests.Helpers;

public class PhoneHelperTests
{
    [Theory]
    [InlineData("0176 123 4567", "+491761234567")]
    [InlineData("+49 176 - 1234 - 567", "+491761234567")]
    [InlineData("00491761234567", "+491761234567")]
    [InlineData("0176/1234567", "+491761234567")]
    [InlineData("1761234567", "+491761234567")]
    public void NormalizeGermanPhone_ShouldReturnStandardFormat(string input, string expected)
    {
        // Act
        var result = PhoneHelper.NormalizeGermanPhone(input);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeGermanPhone_ShouldReturnEmpty_WhenInputIsNullOrEmpty(string? input)
    {
        // Act
        var result = PhoneHelper.NormalizeGermanPhone(input!);

        // Assert
        result.Should().BeEmpty();
    }
}