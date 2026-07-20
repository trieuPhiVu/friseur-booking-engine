using FluentAssertions;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Test toán nghịch đảo px -> block/time của Ticket 02b. Soi các cạm bẫy đã phân tích:
/// off-by-one giáp ranh (float 64/30), NaN/Infinity, mép trên/dưới lưới, DST Berlin, cutoff quá khứ.
/// </summary>
public class TimelineLayoutTests
{
    // Europe/Berlin chạy được trên macOS/Linux/Docker và Windows .NET 6+ (ICU)
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    // ---------- BlockFromTopPx: giáp ranh KHÔNG lệch 1 block ----------
    [Theory]
    [InlineData(0.0, 0)]      // mép trên (09:00)
    [InlineData(63.9, 0)]     // gần cuối ô đầu -> vẫn block 0 (Floor, không nhảy)
    [InlineData(64.0, 1)]     // đúng vạch block 1 -> KHÔNG được ra 0 (bug float 64/30)
    [InlineData(128.0, 2)]
    [InlineData(1216.0, 19)]  // vạch block cuối (18:30)
    public void BlockFromTopPx_TaiGiapRanh_KhongLechBlock(double y, int expected)
        => TimelineLayout.BlockFromTopPx(y).Should().Be(expected);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BlockFromTopPx_YPhiSo_TraSentinelAm1(double y)
        => TimelineLayout.BlockFromTopPx(y).Should().Be(-1);   // KHÔNG rò int.MinValue

    // ---------- IsStartBlock: off-by-one đầu/cuối ----------
    [Theory]
    [InlineData(0, true)]
    [InlineData(19, true)]
    [InlineData(20, false)]   // 19:00 = giờ đóng cửa, không có chỗ bắt đầu
    [InlineData(-1, false)]
    public void IsStartBlock_BienDauCuoi(int block, bool expected)
        => TimelineLayout.IsStartBlock(block).Should().Be(expected);

    // ---------- TimeFromDropY: mép trên hợp lệ, mép dưới null ----------
    [Fact]
    public void TimeFromDropY_MepTren_Tra0900()
    {
        var t = TimelineLayout.TimeFromDropY(new DateOnly(2026, 7, 20), y: 0, Berlin);
        t.Should().NotBeNull();
        t!.Value.Hour.Should().Be(9);
        t.Value.Minute.Should().Be(0);
    }

    [Fact]
    public void TimeFromDropY_MepDuoiLuoi_TraNull()
    {
        // y = GridHeightPx (1280) -> block 20 (giờ đóng cửa) -> ngoài dải bắt đầu -> null
        TimelineLayout.TimeFromDropY(new DateOnly(2026, 7, 20), TimelineLayout.GridHeightPx, Berlin)
            .Should().BeNull();
    }

    // ---------- StartOfBlock: DST Berlin không ném, offset đúng ----------
    [Fact]
    public void StartOfBlock_MuaHe_OffsetCong2h()
    {
        // 2026-03-29 = Chủ nhật cuối tháng 3 (đã sang giờ mùa hè); 09:00 -> +02:00
        var start = TimelineLayout.StartOfBlock(new DateOnly(2026, 3, 29), block: 0, Berlin);
        start.Offset.Should().Be(TimeSpan.FromHours(2));
        start.Hour.Should().Be(9);
    }

    [Fact]
    public void StartOfBlock_MuaDong_OffsetCong1h()
    {
        var start = TimelineLayout.StartOfBlock(new DateOnly(2026, 1, 15), block: 0, Berlin);
        start.Offset.Should().Be(TimeSpan.FromHours(1));
    }

    // ---------- FitsBeforeClose: ca 45' không bị chặn oan ----------
    [Theory]
    [InlineData(18, 45, true)]    // 18:00 + 45' = 18:45 <= 19:00
    [InlineData(19, 45, false)]   // 18:30 + 45' = 19:15 > 19:00
    [InlineData(0, 600, true)]    // full 10 tiếng vừa khít
    [InlineData(0, 630, false)]   // tràn giờ đóng cửa
    public void FitsBeforeClose_DoPhutThuc(int startBlock, int durationMin, bool expected)
        => TimelineLayout.FitsBeforeClose(startBlock, TimeSpan.FromMinutes(durationMin))
            .Should().Be(expected);

    // ---------- CutoffBlock: mirror rule quá khứ 02c ----------
    [Theory]
    [InlineData(9, 14, 0)]    // 09:14 -> vẫn cho xếp block 0 (09:00) = sát phút hiện tại
    [InlineData(10, 0, 2)]    // 10:00 -> block 2
    [InlineData(8, 30, -1)]   // trước giờ mở cửa -> cho mọi block tương lai
    public void CutoffBlock_TheoGioBerlin(int hour, int minute, int expected)
    {
        var now = new DateTimeOffset(2026, 7, 20, hour, minute, 0, TimeSpan.FromHours(2));
        TimelineLayout.CutoffBlock(now).Should().Be(expected);
    }
}
