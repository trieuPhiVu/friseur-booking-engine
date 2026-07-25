using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// (Ticket 06A — Design Tokens) Khóa hành vi các hàm map class Tailwind của Color Restraint System:
///  • <see cref="SchedulerVisuals.ServiceAccent"/>: loại dịch vụ -> màu nền Accent Bar (blue/fuchsia/teal).
///  • <see cref="SchedulerVisuals.SurfaceClass"/>: Status trước, trục thời gian sau (NoShow/Done chìm, live=ring, lố giờ=xám chìm).
///  • <see cref="SchedulerVisuals.StatusChip"/>: chỉ Done/NoShow có chip; còn lại null.
/// </summary>
public class SchedulerVisualsTokenTests
{
    private static readonly TimeSpan Off = TimeSpan.FromHours(2);   // giờ mùa hè Berlin (+02:00)
    private static DateTimeOffset T(int h, int m) => new(2026, 7, 20, h, m, 0, Off);

    private static AppointmentTimelineDto Dto(
        string status = "Confirmed", bool cutting = false, bool chemical = false)
        => new()
        {
            AppointmentId = Guid.NewGuid(),
            StartTime = T(10, 0),
            ServiceEnd = T(10, 30),
            WaitingEnd = T(10, 30),
            EndTime = T(11, 0),
            Status = status,
            IsCutting = cutting,
            IsChemical = chemical,
            BookingRef = "", StaffName = "", StaffTitle = "", BookingSource = "",
            PriceAtBooking = "", CustomerName = "", MaskedCustomerName = "",
            CustomerPhone = "", ServiceName = "",
        };

    // ---------- ServiceAccent: 3 nhánh loại dịch vụ ----------
    [Fact]
    public void ServiceAccent_Cutting_Blue()
        => SchedulerVisuals.ServiceAccent(Dto(cutting: true)).Should().Be("bg-sky-400");

    [Fact]
    public void ServiceAccent_Chemical_Fuchsia()
        => SchedulerVisuals.ServiceAccent(Dto(chemical: true)).Should().Be("bg-purple-400");

    [Fact]
    public void ServiceAccent_Other_Teal()
        => SchedulerVisuals.ServiceAccent(Dto()).Should().Be("bg-emerald-400");

    [Fact]
    public void ServiceAccent_CuttingUuTienTruocChemical()
        => SchedulerVisuals.ServiceAccent(Dto(cutting: true, chemical: true))
            .Should().Be("bg-sky-400");

    // ---------- SurfaceClass: Status ưu tiên trước trục thời gian ----------
    [Fact]
    public void SurfaceClass_NoShow_HongChim_BatKeGio()
        => SchedulerVisuals.SurfaceClass(Dto("NoShow"), T(10, 15))   // giữa khung giờ nhưng vẫn hồng chìm
            .Should().Be("bg-rose-50/80 border border-rose-300 opacity-70");

    [Fact]
    public void SurfaceClass_Done_XamChim_BatKeGio()
        => SchedulerVisuals.SurfaceClass(Dto("Done"), T(10, 15))
            .Should().Be("bg-slate-50/80 border border-slate-200 opacity-60");

    [Fact]
    public void SurfaceClass_ConfirmedLoGio_XamChim_KhongVienDo()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(11, 30)) // now > EndTime -> lùi xuống nền như Done
            .Should().Be("bg-slate-50/80 border border-slate-200 opacity-70");

    [Fact]
    public void SurfaceClass_ConfirmedLoGio_KhongCoVienDoNua()
        // Chốt cứng: ca lố giờ đã BỎ hẳn viền đỏ chói (border-2 border-rose-500) -> không tô đỏ dù đã quá giờ.
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(11, 30))
            .Should().NotContain("rose");

    [Fact]
    public void SurfaceClass_LoGioVaDone_ChimNhungVanPhanBietDuocDoMo()
    {
        // Chủ đích: ca lố giờ chìm CÙNG tông slate như Done nhưng đậm hơn 1 nhịp (opacity-70 vs opacity-60)
        // -> "quá giờ nhưng CHƯA chốt" vẫn hiện diện hơn ca đã Fertig. Test khoá nhịp lệch này khỏi bị gộp.
        var overdue = SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(11, 30)); // now > EndTime
        var done = SchedulerVisuals.SurfaceClass(Dto("Done"), T(11, 30));
        overdue.Should().Contain("opacity-70");
        done.Should().Contain("opacity-60");
        overdue.Should().NotBe(done);
    }

    [Fact]
    public void SurfaceClass_ConfirmedDangDienRa_NenXanhVienMem()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(10, 15)) // Start <= now <= End
            .Should().Be("bg-blue-50/50 border border-blue-300");

    [Fact]
    public void SurfaceClass_ConfirmedSapToi_TrangMacDinh()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(9, 0))   // now < StartTime
            .Should().Be("bg-white border border-slate-200/80");

    [Fact]
    public void SurfaceClass_Cancelled_TrangMacDinh_KhongVienDoDuLoGio()
        => SchedulerVisuals.SurfaceClass(Dto("Cancelled"), T(11, 30)) // lố giờ nhưng không phải Confirmed
            .Should().Be("bg-white border border-slate-200/80");

    // ---------- StatusChip: chỉ Done/NoShow ----------
    [Fact]
    public void StatusChip_Done_FertigChip()
    {
        var chip = SchedulerVisuals.StatusChip("Done");
        chip.Should().NotBeNull();
        chip!.Value.Label.Should().Be("✓ Fertig");
        chip.Value.Class.Should().Be("bg-slate-100 text-slate-800");
    }

    [Fact]
    public void StatusChip_NoShow_NoShowChip()
    {
        var chip = SchedulerVisuals.StatusChip("NoShow");
        chip.Should().NotBeNull();
        chip!.Value.Label.Should().Be("🚫 No-Show");
        chip.Value.Class.Should().Be("bg-rose-100/80 text-rose-800");
    }

    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Cancelled")]
    public void StatusChip_KhongPhaiDoneHoacNoShow_Null(string status)
        => SchedulerVisuals.StatusChip(status).Should().BeNull();

    // ---------- (06H) SourceGridIcon: Online = 🌐, còn lại = 📞 (Direct) ----------
    [Fact]
    public void SourceGridIcon_Online_GlobeIcon()
    {
        var s = SchedulerVisuals.SourceGridIcon("Online");
        s.Icon.Should().Be("🌐");
        s.Title.Should().Be("Online-Buchung");
    }

    [Theory]
    [InlineData("Phone")]
    [InlineData("WalkIn")]
    [InlineData("Internal")]
    [InlineData("")]
    public void SourceGridIcon_KhongPhaiOnline_PhoneDirect(string source)
    {
        var s = SchedulerVisuals.SourceGridIcon(source);
        s.Icon.Should().Be("📞");
        s.Title.Should().Be("Direkt");
    }

    // ---------- (spec) AvatarColor: màu chữ theo tên, ổn định & thuộc palette ----------
    [Fact]
    public void AvatarColor_OnDinh_CungTenCungMau()
        => SchedulerVisuals.AvatarColor("Alex M.")
            .Should().Be(SchedulerVisuals.AvatarColor("Alex M."));

    [Theory]
    [InlineData("Alex M.")]
    [InlineData("Gast")]
    [InlineData("Zoë K.")]
    public void AvatarColor_ThuocPaletteSpec(string name)
        => new[] { "text-blue-600", "text-fuchsia-600", "text-emerald-600", "text-amber-600", "text-rose-600" }
            .Should().Contain(SchedulerVisuals.AvatarColor(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AvatarColor_Rong_SlateTrungTinh(string? name)
        => SchedulerVisuals.AvatarColor(name).Should().Be("text-slate-500");

    // ---------- (spec) SourceLabel: nhãn nguồn tiếng Đức cho pill ----------
    [Theory]
    [InlineData("Online", "Online")]
    [InlineData("App", "App")]
    [InlineData("Phone", "Telefon")]
    [InlineData("WalkIn", "Walk-in")]
    [InlineData("Internal", "Intern")]
    [InlineData("", "Direkt")]
    public void SourceLabel_MapDung(string source, string expected)
        => SchedulerVisuals.SourceLabel(source).Should().Be(expected);

    // ---------- (06H) Initials: viết tắt từ tên ĐÃ ẩn danh (GDPR) ----------
    [Theory]
    [InlineData("Alex M.", "AM")]
    [InlineData("Gast", "G")]
    [InlineData("alex m.", "AM")]   // luôn hoa
    [InlineData("", "?")]
    [InlineData("  ", "?")]
    [InlineData(null, "?")]
    public void Initials_SuyDungTuMaskedName(string? masked, string expected)
        => SchedulerVisuals.Initials(masked).Should().Be(expected);

    // ---------- (07A) ConnectionBadge: trạng thái SignalR -> nhãn Đức + màu chấm/chữ ----------
    [Fact]
    public void ConnectionBadge_Live_XanhLuc()
    {
        var b = SchedulerVisuals.ConnectionBadge(SignalRConnectionState.Live);
        b.Label.Should().Be("Live");
        b.DotClass.Should().Be("bg-emerald-500");
        b.TextClass.Should().Be("text-slate-500");
    }

    [Fact]
    public void ConnectionBadge_Reconnecting_HoPhachNhayPulse()
    {
        var b = SchedulerVisuals.ConnectionBadge(SignalRConnectionState.Reconnecting);
        b.Label.Should().Be("Verbinde…");
        b.DotClass.Should().Be("bg-amber-500 animate-pulse");
        b.TextClass.Should().Be("text-amber-700");
    }

    [Fact]
    public void ConnectionBadge_Disconnected_Do()
    {
        var b = SchedulerVisuals.ConnectionBadge(SignalRConnectionState.Disconnected);
        b.Label.Should().Be("Getrennt");
        b.DotClass.Should().Be("bg-rose-500");
        b.TextClass.Should().Be("text-rose-700");
    }
}
