using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// (Ticket 06A — Design Tokens) Khóa hành vi các hàm map class Tailwind của Color Restraint System:
///  • <see cref="SchedulerVisuals.ServiceAccent"/>: loại dịch vụ -> accent-border trái đúng màu (blue/purple/teal).
///  • <see cref="SchedulerVisuals.SurfaceClass"/>: Status trước, trục thời gian sau (NoShow/Done chìm, live=ring, lố giờ=đỏ).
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
        => SchedulerVisuals.ServiceAccent(Dto(cutting: true)).Should().Be("border-l-4 border-l-blue-600");

    [Fact]
    public void ServiceAccent_Chemical_Purple()
        => SchedulerVisuals.ServiceAccent(Dto(chemical: true)).Should().Be("border-l-4 border-l-purple-600");

    [Fact]
    public void ServiceAccent_Other_Teal()
        => SchedulerVisuals.ServiceAccent(Dto()).Should().Be("border-l-4 border-l-teal-500");

    [Fact]
    public void ServiceAccent_CuttingUuTienTruocChemical()
        => SchedulerVisuals.ServiceAccent(Dto(cutting: true, chemical: true))
            .Should().Be("border-l-4 border-l-blue-600");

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
    public void SurfaceClass_ConfirmedLoGio_VienDo()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(11, 30)) // now > EndTime
            .Should().Be("bg-rose-50/40 border-2 border-rose-500");

    [Fact]
    public void SurfaceClass_ConfirmedDangDienRa_RingXanh()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(10, 15)) // Start <= now <= End
            .Should().Be("bg-white border border-slate-300/90 ring-2 ring-blue-500");

    [Fact]
    public void SurfaceClass_ConfirmedSapToi_TrangMacDinh()
        => SchedulerVisuals.SurfaceClass(Dto("Confirmed"), T(9, 0))   // now < StartTime
            .Should().Be("bg-white border border-slate-300/90");

    [Fact]
    public void SurfaceClass_Cancelled_TrangMacDinh_KhongVienDoDuLoGio()
        => SchedulerVisuals.SurfaceClass(Dto("Cancelled"), T(11, 30)) // lố giờ nhưng không phải Confirmed
            .Should().Be("bg-white border border-slate-300/90");

    // ---------- StatusChip: chỉ Done/NoShow ----------
    [Fact]
    public void StatusChip_Done_FertigChip()
    {
        var chip = SchedulerVisuals.StatusChip("Done");
        chip.Should().NotBeNull();
        chip!.Value.Label.Should().Be("✓ Fertig");
        chip.Value.Class.Should().Be("bg-slate-200 text-slate-700");
    }

    [Fact]
    public void StatusChip_NoShow_NoShowChip()
    {
        var chip = SchedulerVisuals.StatusChip("NoShow");
        chip.Should().NotBeNull();
        chip!.Value.Label.Should().Be("🚫 No-Show");
        chip.Value.Class.Should().Be("bg-rose-100 text-rose-800");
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
}
