using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.States;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Test bộ lọc Board Toolbar client-side (Ticket 07C): Mitarbeiter ẩn nguyên CỘT thợ;
/// Status/Quelle lọc ca trong cột LẪN Sảnh chờ. WartelisteCount (đếm tải Toolbar) KHÔNG bị lọc,
/// và ClearFilters gỡ sạch. Cùng cơ chế reactive (mutate + NotifyStateChanged) như Search.
/// </summary>
public class SchedulerStateFilterTests
{
    private static readonly Guid StaffHoa = Guid.NewGuid();
    private static readonly Guid StaffMai = Guid.NewGuid();

    private static AppointmentTimelineDto Appt(
        Guid staffId, string customer = "Alex Müller", string status = "Confirmed", string source = "Online")
        => new()
        {
            AppointmentId = Guid.NewGuid(),
            StaffId = staffId,
            StaffName = staffId == SchedulerState.WartelisteStaffId ? "—" : "Hoa",
            StaffTitle = "x",
            BookingRef = "REF000",
            CustomerName = customer,
            MaskedCustomerName = AppointmentTimelineDto.MaskName(customer),
            CustomerPhone = "0000",
            ServiceName = "Waschen",
            Status = status,
            BookingSource = source,
        };

    private static SchedulerState StateWith(params AppointmentTimelineDto[] appts)
        => new()
        {
            AllStaff =
            [
                new StaffDto { Id = StaffHoa, Name = "Hoa", Title = "Stylistin" },
                new StaffDto { Id = StaffMai, Name = "Mai", Title = "Meisterin" },
            ],
            Appointments = appts.ToList(),
        };

    [Fact]
    public void MacDinh_KhongLoc_HienDuCotVaCa()
    {
        var state = StateWith(Appt(StaffHoa), Appt(StaffMai));

        state.HasActiveFilters.Should().BeFalse();
        state.StaffColumns.Should().HaveCount(2);
        state.StaffColumns.Should().OnlyContain(c => c.Items.Count == 1);
    }

    [Fact]
    public void LocMitarbeiter_AnNguyenCotTho()
    {
        var state = StateWith(Appt(StaffHoa), Appt(StaffMai));

        state.ToggleStaff(StaffMai);

        state.HasActiveFilters.Should().BeTrue();
        state.HiddenStaffCount.Should().Be(1);
        state.StaffColumns.Should().ContainSingle(c => c.StaffId == StaffHoa);
        state.StaffColumns.Should().NotContain(c => c.StaffId == StaffMai);
    }

    [Fact]
    public void LocStatus_GiauCaTrongCotVaSanhCho()
    {
        var state = StateWith(
            Appt(StaffHoa, status: "Confirmed"),
            Appt(StaffHoa, status: "Done"),
            Appt(SchedulerState.WartelisteStaffId, status: "Done"));

        state.ToggleStatus("Done");

        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items
            .Should().ContainSingle(a => a.Status == "Confirmed");
        state.InboxItems.Should().BeEmpty();   // ca Done ở Sảnh chờ cũng bị giấu
    }

    [Fact]
    public void LocQuelle_ChiGiuNguonConHien()
    {
        var state = StateWith(
            Appt(StaffHoa, source: "Online"),
            Appt(StaffHoa, source: "WalkIn"));

        state.ToggleSource("WalkIn");

        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items
            .Should().ContainSingle(a => a.BookingSource == "Online");
    }

    [Fact]
    public void WartelisteCount_KhongBiLoc_GiuDemTaiCaNgay()
    {
        var state = StateWith(
            Appt(SchedulerState.WartelisteStaffId, status: "Confirmed"),
            Appt(SchedulerState.WartelisteStaffId, status: "Done"));

        state.ToggleStatus("Done");

        state.InboxItems.Should().HaveCount(1);   // danh sách hiển thị đã lọc
        state.WartelisteCount.Should().Be(2);     // đếm tải Toolbar vẫn cả ngày
    }

    [Fact]
    public void Toggle_LanHai_HienLai()
    {
        var state = StateWith(Appt(StaffMai));

        state.ToggleStaff(StaffMai);   // ẩn
        state.ToggleStaff(StaffMai);   // hiện lại

        state.HasActiveFilters.Should().BeFalse();
        state.StaffColumns.Should().Contain(c => c.StaffId == StaffMai);
    }

    [Fact]
    public void ClearFilters_GoSachMoiNhom()
    {
        var state = StateWith(Appt(StaffHoa, status: "Done", source: "WalkIn"));
        state.ToggleStaff(StaffHoa);
        state.ToggleStatus("Done");
        state.ToggleSource("WalkIn");

        state.ClearFilters();

        state.HasActiveFilters.Should().BeFalse();
        state.HiddenStaffCount.Should().Be(0);
        state.HiddenStatusCount.Should().Be(0);
        state.HiddenSourceCount.Should().Be(0);
    }

    [Fact]
    public void Toggle_BanReRender()
    {
        var state = StateWith(Appt(StaffHoa));
        var hits = 0;
        state.OnStateChanged += () => hits++;

        state.ToggleStatus("Done");
        state.ToggleSource("WalkIn");

        hits.Should().Be(2);
    }

    [Fact]
    public void ClearFilters_KhiKhongCoGi_KhongReRenderThua()
    {
        var state = StateWith(Appt(StaffHoa));
        var hits = 0;
        state.OnStateChanged += () => hits++;

        state.ClearFilters();

        hits.Should().Be(0);
    }
}
