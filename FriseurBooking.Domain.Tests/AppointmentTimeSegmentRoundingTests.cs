using FluentAssertions;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Tests;

/// <summary>
/// Khóa chính sách làm tròn phút -> block 30' của AppointmentTimeSegment:
///  • Pha ACTIVE (Service, Styling+buffer) = CEIL (làm tròn LÊN) -> không bao giờ giữ chỗ thiếu giờ thợ.
///  • Pha WAITING (thợ rảnh) = Round (không phình oan thời gian rảnh).
/// Chống regression về Math.Round cũ (từng làm svc 35/40' co về 1 block = 30' -> under-book thợ).
/// </summary>
public class AppointmentTimeSegmentRoundingTests
{
    // ---------- Pha Service: CEIL, không bao giờ round-down ----------
    [Theory]
    [InlineData(30, 1)]   // khớp đúng
    [InlineData(31, 2)]   // 1.03 -> 2 (chỉ hơn 1' cũng phải chiếm trọn block sau -> không cho ca khác đè)
    [InlineData(35, 2)]   // 1.17 -> 2 (Round cũ ra 1 = THIẾU giờ thợ)
    [InlineData(40, 2)]   // 1.33 -> 2 (Round cũ ra 1)
    [InlineData(45, 2)]   // 1.5  -> 2
    [InlineData(60, 2)]   // khớp đúng
    [InlineData(1, 1)]    // ca siêu ngắn vẫn chiếm >= 1 block
    public void CreateFromMinutes_PhaService_LuonCeil(int serviceMinutes, int expectedBlocks)
        => AppointmentTimeSegment.CreateFromMinutes(serviceMinutes, 0, 0, 0)
            .ServiceBlocks.Should().Be(expectedBlocks);

    // ---------- Pha Styling + buffer: CEIL ----------
    [Theory]
    [InlineData(0, 15, 1)]    // buffer 15' -> 1 block trọn (breather)
    [InlineData(20, 15, 2)]   // 35' -> 1.17 -> 2 (Round cũ ra 1)
    [InlineData(30, 0, 1)]    // khớp
    [InlineData(60, 45, 4)]   // 105' -> 3.5 -> 4
    public void CreateFromMinutes_PhaStylingKemBuffer_LuonCeil(int stylingMinutes, int bufferMinutes, int expectedBlocks)
        => AppointmentTimeSegment.CreateFromMinutes(30, 0, stylingMinutes, bufferMinutes)
            .StylingBlocks.Should().Be(expectedBlocks);

    // ---------- Pha Waiting: giữ Round (thợ rảnh, không phình oan) ----------
    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 1)]   // 0.5 -> 1 (AwayFromZero)
    [InlineData(35, 1)]   // 1.17 -> 1 (round-down chấp nhận: pha rảnh)
    [InlineData(45, 2)]   // 1.5 -> 2
    public void CreateFromMinutes_PhaWaiting_GiuRound(int waitingMinutes, int expectedBlocks)
        => AppointmentTimeSegment.CreateFromMinutes(30, waitingMinutes, 0, 0)
            .WaitingBlocks.Should().Be(expectedBlocks);

    // ---------- Factory từ mốc DateTime đồng bộ chính sách ----------
    [Fact]
    public void CreateFromDateTimeBounds_DongBoChinhSachCeilVoiCreateFromMinutes()
    {
        var start = new DateTime(2026, 7, 20, 9, 0, 0);
        // svc 40' (09:00->09:40), wait 0, styling 20' (09:40->10:00)
        var seg = AppointmentTimeSegment.CreateFromDateTimeBounds(
            start, start.AddMinutes(40), start.AddMinutes(40), start.AddMinutes(60));

        seg.ServiceBlocks.Should().Be(2);   // 40' -> CEIL 2 block
        seg.StylingBlocks.Should().Be(1);   // 20' -> CEIL 1 block
    }

    // ---------- ĐỐI XỨNG: lịch cũ (bounds) vs khách mới (minutes) ra CÙNG số block ----------
    // Bất biến sống còn cho BuildTimelines: cùng cấu hình dịch vụ -> cùng dấu chân block, dù đi qua
    // factory nào. Lệch ở đây = ca cũ và ca mới đè/hụt lẫn nhau lúc dựng bản đồ tải.
    [Theory]
    [InlineData(30, 0, 0, 0)]     // ca cắt 30'
    [InlineData(35, 0, 20, 0)]    // svc lẻ 35' + styling 20' (đều ceil)
    [InlineData(40, 15, 40, 0)]   // đủ 3 pha, waiting round
    [InlineData(45, 45, 45, 0)]   // waiting 1.5 -> round-up 2
    [InlineData(25, 30, 25, 15)]  // có buffer gộp vào styling
    public void HaiFactory_CungCauHinh_RaCungSoBlock(int svc, int wait, int sty, int buf)
    {
        var fromMinutes = AppointmentTimeSegment.CreateFromMinutes(svc, wait, sty, buf);

        // Dựng mốc DateTime tương ứng: buffer gộp vào pha styling (đúng như CreateFromMinutes cộng sty+buf).
        var start = new DateTime(2026, 7, 20, 9, 0, 0);
        var svcEnd = start.AddMinutes(svc);
        var waitEnd = svcEnd.AddMinutes(wait);
        var end = waitEnd.AddMinutes(sty + buf);
        var fromBounds = AppointmentTimeSegment.CreateFromDateTimeBounds(start, svcEnd, waitEnd, end);

        fromBounds.ServiceBlocks.Should().Be(fromMinutes.ServiceBlocks);
        fromBounds.WaitingBlocks.Should().Be(fromMinutes.WaitingBlocks);
        fromBounds.StylingBlocks.Should().Be(fromMinutes.StylingBlocks);
        fromBounds.TotalBlocks.Should().Be(fromMinutes.TotalBlocks);
    }
}
