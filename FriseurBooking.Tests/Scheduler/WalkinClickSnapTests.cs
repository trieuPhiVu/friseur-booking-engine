using FluentAssertions;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Ticket 10A — TimelineLayout.TimeFromClickY: quy Y(px) của cú chạm ô trống -> mốc bắt đầu walk-in
/// đã SNAP 15' (mịn gấp đôi block 30'). Soi: mốc khít, làm tròn về 15' gần nhất, kẹp mép trên,
/// chặn sau 18:45 (giờ đóng cửa), và bất biến với DST mùa hè Berlin (+02:00).
/// </summary>
public class WalkinClickSnapTests
{
    // .NET 6+ hiểu IANA id trên mọi nền (ICU) -> khớp IDateTimeProvider.BerlinTimeZone.
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly Day = new(2026, 7, 20);   // giữa hè -> offset +02:00

    // px cho 1 phút = 64/30; TopPx của mốc "minutesFromOpen" phút kể từ 09:00.
    private static double Px(int minutesFromOpen) => minutesFromOpen * TimelineLayout.PixelsPerMinute;

    [Fact]
    public void MepTren_La0900()
    {
        var r = TimelineLayout.TimeFromClickY(Day, 0, Berlin);

        r.Should().NotBeNull();
        r!.Value.Hour.Should().Be(9);
        r.Value.Minute.Should().Be(0);
        r.Value.Offset.Should().Be(TimeSpan.FromHours(2));   // DST mùa hè Berlin
    }

    [Theory]
    [InlineData(15, 9, 15)]    // TopPx(09:15) -> 09:15
    [InlineData(60, 10, 0)]    // TopPx(10:00) -> 10:00
    [InlineData(585, 18, 45)]  // TopPx(18:45) = mốc bắt đầu 15' CUỐI trước giờ đóng cửa
    public void ChamDungMoc15_TraDungGio(int minutesFromOpen, int expectedHour, int expectedMinute)
    {
        var r = TimelineLayout.TimeFromClickY(Day, Px(minutesFromOpen), Berlin);

        r.Should().NotBeNull();
        r!.Value.Hour.Should().Be(expectedHour);
        r.Value.Minute.Should().Be(expectedMinute);
    }

    [Theory]
    [InlineData(20, 9, 15)]    // 20' -> gần 15' nhất -> 09:15
    [InlineData(70, 10, 15)]   // 70' -> làm tròn lên 75' -> 10:15
    [InlineData(50, 9, 45)]    // 50' -> gần 45' nhất -> 09:45
    public void LamTronVeMoc15GanNhat(int minutesFromOpen, int expectedHour, int expectedMinute)
    {
        var r = TimelineLayout.TimeFromClickY(Day, Px(minutesFromOpen), Berlin);

        r.Should().NotBeNull();
        r!.Value.Hour.Should().Be(expectedHour);
        r.Value.Minute.Should().Be(expectedMinute);
    }

    [Fact]
    public void YAm_KepVeMepTren_0900()
    {
        var r = TimelineLayout.TimeFromClickY(Day, -50, Berlin);

        r.Should().NotBeNull();
        r!.Value.Hour.Should().Be(9);
        r.Value.Minute.Should().Be(0);
    }

    [Fact]
    public void ChamSau1845_TraNull()
    {
        // TopPx(19:00) = 600' -> snap ra 600' (>585) -> không còn 15' trước giờ đóng cửa.
        var r = TimelineLayout.TimeFromClickY(Day, Px(600), Berlin);
        r.Should().BeNull();
    }

    [Fact]
    public void SatMep1900_LamTronLen_TraNull()
    {
        // 593' -> làm tròn lên 600' (19:00) -> null (không có nhịp 15' bắt đầu tại/hậu giờ đóng cửa).
        var r = TimelineLayout.TimeFromClickY(Day, Px(593), Berlin);
        r.Should().BeNull();
    }

    [Fact]
    public void YPhiSo_TraNull()
    {
        TimelineLayout.TimeFromClickY(Day, double.NaN, Berlin).Should().BeNull();
        TimelineLayout.TimeFromClickY(Day, double.PositiveInfinity, Berlin).Should().BeNull();
    }
}
