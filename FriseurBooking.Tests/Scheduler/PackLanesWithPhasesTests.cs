using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Ticket 04A + Cascade — xếp NHẬN-PHA: ca ngắn lồng gọn vào pha Ủ (Warten) KHÔNG ép host co width,
/// và các ca trùng giờ được XẾP CHỒNG (cascade, cap 2 + badge "+N") thay cho lane-split "chia đôi cột" cũ.
/// Soi: lồng hợp lệ, đè pha active -> cascade, không hồi quy ca đơn pha, NHIỀU khách lồng/gap, và cap+overflow.
/// </summary>
public class PackLanesWithPhasesTests
{
    private static readonly TimeSpan Off = TimeSpan.FromHours(2);   // 2026-07-20 = giờ mùa hè Berlin (+02:00)
    private static readonly Guid Staff = Guid.NewGuid();

    private static DateTimeOffset T(int h, int m) => new(2026, 7, 20, h, m, 0, Off);

    // Ca 3 pha: Service (svc') -> Warten (wait') -> Styling (style'). wait+style = 0 -> ca đơn pha.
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

    private static PositionedAppointment Find(IReadOnlyList<PositionedAppointment> r, Guid id)
        => r.Single(p => p.Dto.AppointmentId == id);

    // ---------- (1) Lồng hợp lệ: B nằm gọn trong pha Ủ của A ----------
    [Fact]
    public void CaLongGonPhaU_HostGiuFullWidth_BDuocDanhDauLong()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var items = new[]
        {
            Multi(9, 0, 30, 60, 30, a),   // 09:00 Service->09:30, Warten->10:30, Styling->11:00
            Single(9, 30, 30, b),         // 09:30–10:00: nằm gọn trong gap [09:30,10:30]
        };

        var r = TimelineLayout.PackLanesWithPhases(items);

        var pa = Find(r, a);
        var pb = Find(r, b);

        pa.LaneCount.Should().Be(1);      // host KHÔNG co width
        pa.IsNested.Should().BeFalse();
        pb.LaneCount.Should().Be(1);      // ca lồng kế thừa lane host -> full width lane
        pb.IsNested.Should().BeTrue();
        pb.HostId.Should().Be(a);
    }

    // ---------- (2) Đè vào pha Service (trùng thợ thật) -> KHÔNG lồng, xếp CHỒNG (cascade) ----------
    [Fact]
    public void CaDeVaoPhaService_KhongLong_XepChongCascade()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var items = new[]
        {
            Multi(9, 0, 30, 60, 30, a),   // Service [09:00,09:30]
            Single(9, 15, 30, b),         // 09:15–09:45: chồng lên pha Service của A
        };

        var r = TimelineLayout.PackLanesWithPhases(items);

        Find(r, a).IsNested.Should().BeFalse();
        Find(r, b).IsNested.Should().BeFalse();
        // Cascade thay lane-split: KHÔNG chia đôi cột (LaneCount==1); a là thẻ đáy, b đè lên.
        Find(r, a).CascadeIndex.Should().Be(0);
        Find(r, b).CascadeIndex.Should().Be(1);
        Find(r, a).LaneCount.Should().Be(1);
        Find(r, b).LaneCount.Should().Be(1);
    }

    // ---------- (3) Không hồi quy hành vi cũ cho ca đơn pha ----------
    [Fact]
    public void CaDonPha_DungMotMinh_FullWidthNhuCu()
    {
        var a = Guid.NewGuid();
        var r = TimelineLayout.PackLanesWithPhases(new[] { Single(9, 0, 60, a) });

        r.Should().HaveCount(1);
        Find(r, a).LaneCount.Should().Be(1);
        Find(r, a).IsNested.Should().BeFalse();
    }

    [Fact]
    public void HaiCaDonPhaChongNhau_XepChongCascade_KhongLong()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var items = new[] { Single(9, 0, 60, a), Single(9, 30, 60, b) };   // chồng [09:30,10:00]

        var r = TimelineLayout.PackLanesWithPhases(items);

        Find(r, a).CascadeIndex.Should().Be(0);   // thẻ đáy
        Find(r, b).CascadeIndex.Should().Be(1);   // thẻ đè lên
        Find(r, a).LaneCount.Should().Be(1);       // KHÔNG còn chia đôi cột
        r.Any(p => p.IsNested).Should().BeFalse();
    }

    // ---------- (4) Nhiều khách lồng/gap: các ca lồng TUẦN TỰ đều được lồng (bỏ giới hạn v1) ----------
    [Fact]
    public void HaiCaTuanTuCungLotGap_CaHaiDeuDuocLong()
    {
        var a = Guid.NewGuid();
        var b1 = Guid.NewGuid();
        var b2 = Guid.NewGuid();
        var items = new[]
        {
            Multi(9, 0, 30, 60, 30, a),   // gap [09:30,10:30]
            Single(9, 30, 30, b1),        // 09:30–10:00
            Single(10, 0, 30, b2),        // 10:00–10:30 (cùng lọt gap, KHÔNG chạm b1)
        };

        var r = TimelineLayout.PackLanesWithPhases(items);

        r.Count(p => p.IsNested).Should().Be(2);   // cả hai cùng lồng
        Find(r, b1).IsNested.Should().BeTrue();
        Find(r, b2).IsNested.Should().BeTrue();
        Find(r, b1).HostId.Should().Be(a);
        Find(r, b2).HostId.Should().Be(a);
        Find(r, a).IsNested.Should().BeFalse();
    }

    // ---------- (5) Cascade cap = 2: ca thứ 3 KHÔNG render, dồn vào OverflowItems của thẻ thứ 2 ----------
    [Fact]
    public void BaCaTrungGio_CapHaiThe_CaThuBaVaoOverflow()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var items = new[]
        {
            Single(9, 0, 60, a),    // [09:00,10:00]
            Single(9, 10, 60, b),   // [09:10,10:10] — chồng a
            Single(9, 20, 60, c),   // [09:20,10:20] — chồng b -> cùng 1 cụm 3 ca
        };

        var r = TimelineLayout.PackLanesWithPhases(items);

        r.Should().HaveCount(2);                       // chỉ 2 thẻ render
        r.Any(p => p.Dto.AppointmentId == c).Should().BeFalse();   // ca thứ 3 bị ẩn
        Find(r, a).CascadeIndex.Should().Be(0);
        Find(r, b).CascadeIndex.Should().Be(1);
        Find(r, b).OverflowItems.Should().NotBeNull();
        Find(r, b).OverflowItems!.Should().ContainSingle(x => x.AppointmentId == c);
    }
}
