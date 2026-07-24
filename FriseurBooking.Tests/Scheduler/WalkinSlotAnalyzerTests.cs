using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Ticket 10C — WalkinSlotAnalyzer: bộ não real-time của Quick Walk-in Popover.
/// Soi 3 nhánh feedback (Passt / Eingeschoben / Double-booked), MaxActiveMinutes (runway trống),
/// và các mép giáp ranh: sát ca kế, sát giờ đóng cửa, kéo lố khỏi pha Ủ.
/// Số liệu phải KHỚP với PackLanesWithPhases (cùng luật FindWaitingHost/ActiveSegments).
/// </summary>
public class WalkinSlotAnalyzerTests
{
    private static readonly TimeSpan Off = TimeSpan.FromHours(2);   // 2026-07-20 = giờ mùa hè Berlin (+02:00)
    private static readonly Guid Staff = Guid.NewGuid();

    private static DateTimeOffset T(int h, int m) => new(2026, 7, 20, h, m, 0, Off);

    // Ca 3 pha: Service (svc') -> Warten (wait') -> Styling (style'). wait+style=0 -> ca đơn pha.
    private static AppointmentTimelineDto Multi(int sh, int sm, int svc, int wait, int style, Guid id)
    {
        var start = T(sh, sm);
        var svcEnd = start.AddMinutes(svc);
        var waitEnd = svcEnd.AddMinutes(wait);
        var end = waitEnd.AddMinutes(style);
        return new AppointmentTimelineDto
        {
            AppointmentId = id,
            StaffId = Staff,
            StartTime = start,
            ServiceEnd = svcEnd,
            WaitingEnd = waitEnd,
            EndTime = end,
            IsMultiPhase = (wait + style) > 0,
            Status = "Confirmed",
            BookingRef = "", StaffName = "", StaffTitle = "", BookingSource = "",
            PriceAtBooking = "", CustomerName = "", MaskedCustomerName = "",
            CustomerPhone = "", ServiceName = "",
        };
    }

    private static AppointmentTimelineDto Single(int sh, int sm, int dur, Guid id)
        => Multi(sh, sm, dur, 0, 0, id);

    // ---------- (1) Lịch trống hoàn toàn: Passt, runway tới giờ đóng cửa ----------
    [Fact]
    public void LichTrong_Passt_RunwayToGioDongCua()
    {
        var fit = WalkinSlotAnalyzer.Analyze(T(9, 0), 30, Array.Empty<AppointmentTimelineDto>());

        fit.Banner.Should().Be(WalkinBanner.Ok);
        fit.OverlapsActive.Should().BeFalse();
        fit.LandsInWaiting.Should().BeFalse();
        fit.HostId.Should().BeNull();
        fit.MaxActiveMinutes.Should().Be(600);   // 09:00 -> 19:00 = 10h
    }

    // ---------- (2) Lồng gọn pha Ủ -> Eingeschoben, host trả về ----------
    [Fact]
    public void LotGonPhaU_Eingeschoben_TraVeHost()
    {
        var host = Guid.NewGuid();
        var neighbors = new[] { Multi(9, 0, 30, 60, 30, host) };   // gap Ủ [09:30, 10:30]

        var fit = WalkinSlotAnalyzer.Analyze(T(9, 30), 30, neighbors);   // 09:30–10:00 nằm gọn trong gap

        fit.Banner.Should().Be(WalkinBanner.Nested);
        fit.LandsInWaiting.Should().BeTrue();
        fit.OverlapsActive.Should().BeFalse();
        fit.HostId.Should().Be(host);
        fit.MaxActiveMinutes.Should().Be(60);   // 09:30 -> 10:30 (pha Styling host bắt đầu ở WaitingEnd)
    }

    // ---------- (3) Đè pha Service ca cũ -> Double-booked + số phút lố ----------
    [Fact]
    public void DePhaService_DoubleBooked_DemPhutLo()
    {
        var other = Guid.NewGuid();
        var neighbors = new[] { Multi(9, 0, 30, 60, 30, other) };   // Service [09:00, 09:30]

        var fit = WalkinSlotAnalyzer.Analyze(T(9, 15), 30, neighbors);   // 09:15–09:45 đè 15' lên Service

        fit.Banner.Should().Be(WalkinBanner.DoubleBooked);
        fit.OverlapsActive.Should().BeTrue();
        fit.LandsInWaiting.Should().BeFalse();
        fit.OverflowMinutes.Should().Be(15);     // [09:15,09:30] đè Service
        fit.MaxActiveMinutes.Should().Be(0);     // start đã nằm trong pha active -> hết runway
    }

    // ---------- (4) Kéo lố khỏi pha Ủ vào pha Styling host -> tụt từ Nested sang Double-booked ----------
    [Fact]
    public void KeoLoKhoiPhaU_Tut_NestedSangDoubleBooked()
    {
        var host = Guid.NewGuid();
        var neighbors = new[] { Multi(9, 0, 30, 60, 30, host) };   // Ủ [09:30,10:30], Styling [10:30,11:00]

        // 09:30 + 75' = 10:45 -> lố 15' vào pha Styling host
        var fit = WalkinSlotAnalyzer.Analyze(T(9, 30), 75, neighbors);

        fit.Banner.Should().Be(WalkinBanner.DoubleBooked);
        fit.OverlapsActive.Should().BeTrue();
        fit.LandsInWaiting.Should().BeFalse();   // end > WaitingEnd nên không còn "lọt gọn"
        fit.OverflowMinutes.Should().Be(15);     // [10:30,10:45] đè Styling
    }

    // ---------- (5) Runway bị chặn bởi ca kế tiếp (không phải giờ đóng cửa) ----------
    [Fact]
    public void RunwayChanBoiCaKeTiep()
    {
        var next = Guid.NewGuid();
        var neighbors = new[] { Single(10, 0, 60, next) };   // ca kế 10:00–11:00

        var fit = WalkinSlotAnalyzer.Analyze(T(9, 0), 30, neighbors);

        fit.Banner.Should().Be(WalkinBanner.Ok);
        fit.OverlapsActive.Should().BeFalse();
        fit.MaxActiveMinutes.Should().Be(60);    // 09:00 -> 10:00 (đầu ca kế)
    }

    // ---------- (6) Đúng mép đầu ca kế: [start,end) chạm mép nhưng KHÔNG đè (half-open) ----------
    [Fact]
    public void ChamMepDauCaKe_KhongCoiLaDe()
    {
        var next = Guid.NewGuid();
        var neighbors = new[] { Single(9, 30, 60, next) };   // ca kế 09:30–10:30

        var fit = WalkinSlotAnalyzer.Analyze(T(9, 0), 30, neighbors);   // 09:00–09:30 sát mép 09:30

        fit.OverlapsActive.Should().BeFalse();   // end == next.Start -> giao = 0
        fit.Banner.Should().Be(WalkinBanner.Ok);
        fit.MaxActiveMinutes.Should().Be(30);
    }

    // ---------- (7) Runway bị chặn bởi giờ đóng cửa (không có ca nào sau) ----------
    [Fact]
    public void RunwayChanBoiGioDongCua()
    {
        var fit = WalkinSlotAnalyzer.Analyze(T(18, 0), 30, Array.Empty<AppointmentTimelineDto>());

        fit.MaxActiveMinutes.Should().Be(60);    // 18:00 -> 19:00
        fit.Banner.Should().Be(WalkinBanner.Ok);
    }

    // ---------- (8) Lồng gọn nhưng có ca thứ 3 đè trong gap -> KHÔNG còn "lọt gọn", báo trùng ----------
    [Fact]
    public void CoCaThuBaDeTrongGap_KhongLong_BaoTrung()
    {
        var host = Guid.NewGuid();
        var intruder = Guid.NewGuid();
        var neighbors = new[]
        {
            Multi(9, 0, 30, 60, 30, host),    // gap Ủ [09:30,10:30]
            Single(9, 45, 30, intruder),      // 09:45–10:15: ca active khác nằm trong gap
        };

        var fit = WalkinSlotAnalyzer.Analyze(T(9, 30), 30, neighbors);   // 09:30–10:00, đè intruder 15'

        fit.OverlapsActive.Should().BeTrue();
        fit.LandsInWaiting.Should().BeFalse();   // overflow>0 -> không đánh dấu lồng
        fit.OverflowMinutes.Should().Be(15);     // [09:45,10:00] đè intruder
    }

    // ---------- (9) Thời lượng 0 / âm không ném, coi như không đè ----------
    [Fact]
    public void ThoiLuongKhongDuong_KhongNem()
    {
        var other = Guid.NewGuid();
        var neighbors = new[] { Single(9, 0, 60, other) };

        var act = () => WalkinSlotAnalyzer.Analyze(T(9, 0), -15, neighbors);

        act.Should().NotThrow();
        act().OverlapsActive.Should().BeFalse();   // end kẹp về start -> khoảng rỗng
    }
}
