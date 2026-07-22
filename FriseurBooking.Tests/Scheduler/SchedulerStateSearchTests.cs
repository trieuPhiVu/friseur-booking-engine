using FluentAssertions;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.LandingPage.States;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Test bộ lọc tìm kiếm client-side (Ticket 07B): ô Search ở Global Nav ghi vào SchedulerState.SetSearch;
/// StaffColumns + InboxItems chỉ giữ ca khớp từ khóa, còn WartelisteCount (đếm tải Toolbar) KHÔNG bị lọc.
/// </summary>
public class SchedulerStateSearchTests
{
    private static readonly Guid StaffHoa = Guid.NewGuid();

    private static AppointmentTimelineDto Appt(
        Guid staffId, string customer, string service = "Waschen", string bookingRef = "REF000", string phone = "0000")
        => new()
        {
            AppointmentId = Guid.NewGuid(),
            StaffId = staffId,
            StaffName = staffId == SchedulerState.WartelisteStaffId ? "—" : "Hoa",
            StaffTitle = "x",
            BookingRef = bookingRef,
            CustomerName = customer,
            MaskedCustomerName = AppointmentTimelineDto.MaskName(customer),
            CustomerPhone = phone,
            ServiceName = service,
            Status = "Confirmed",
        };

    private static SchedulerState StateWith(params AppointmentTimelineDto[] appts)
        => new()
        {
            // Cột thợ suy từ AllStaff (danh bạ thợ THẬT), độc lập với ca -> phải seed thợ Hoa.
            AllStaff = [new StaffDto { Id = StaffHoa, Name = "Hoa", Title = "Stylistin" }],
            Appointments = appts.ToList(),
        };

    [Fact]
    public void KhongCoTuKhoa_HienTatCa()
    {
        var state = StateWith(
            Appt(StaffHoa, "Alex Müller"),
            Appt(SchedulerState.WartelisteStaffId, "Bea Klein"));

        state.HasSearch.Should().BeFalse();
        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items.Should().HaveCount(1);
        state.InboxItems.Should().HaveCount(1);
    }

    [Fact]
    public void LocTheoTenKhach_ChiGiuCaKhop()
    {
        var state = StateWith(
            Appt(StaffHoa, "Alex Müller"),
            Appt(StaffHoa, "Chris Bauer"));

        state.SetSearch("müller");   // case-insensitive

        state.HasSearch.Should().BeTrue();
        var col = state.StaffColumns.Single(c => c.StaffId == StaffHoa);
        col.Items.Should().ContainSingle(a => a.CustomerName == "Alex Müller");
    }

    [Fact]
    public void LocTheoBookingRef_VaDichVu_VaSDT()
    {
        var state = StateWith(
            Appt(StaffHoa, "Alex Müller", service: "Färben", bookingRef: "ABC123", phone: "017699"),
            Appt(StaffHoa, "Chris Bauer", service: "Waschen", bookingRef: "XYZ999", phone: "030111"));

        state.SetSearch("abc123");
        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items.Should().ContainSingle(a => a.BookingRef == "ABC123");

        state.SetSearch("färben");
        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items.Should().ContainSingle(a => a.ServiceName == "Färben");

        state.SetSearch("017699");
        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items.Should().ContainSingle(a => a.CustomerPhone == "017699");
    }

    [Fact]
    public void LocApDungCaChoSanhCho_InboxItems()
    {
        var state = StateWith(
            Appt(SchedulerState.WartelisteStaffId, "Alex Müller"),
            Appt(SchedulerState.WartelisteStaffId, "Chris Bauer"));

        state.SetSearch("bauer");

        state.InboxItems.Should().ContainSingle(a => a.CustomerName == "Chris Bauer");
    }

    [Fact]
    public void WartelisteCount_KhongBiLoc_GiuDemTaiCaNgay()
    {
        var state = StateWith(
            Appt(SchedulerState.WartelisteStaffId, "Alex Müller"),
            Appt(SchedulerState.WartelisteStaffId, "Chris Bauer"));

        state.SetSearch("bauer");

        state.InboxItems.Should().HaveCount(1);        // danh sách hiển thị đã lọc
        state.WartelisteCount.Should().Be(2);          // đếm tải Toolbar vẫn cả ngày
    }

    [Fact]
    public void SetSearch_TrungGiaTri_KhongBanReRenderThua()
    {
        var state = StateWith(Appt(StaffHoa, "Alex Müller"));
        var hits = 0;
        state.OnStateChanged += () => hits++;

        state.SetSearch("alex");
        state.SetSearch("alex");   // trùng -> bỏ qua

        hits.Should().Be(1);
    }

    [Fact]
    public void TuKhoaToanKhoangTrang_CoiNhuKhongLoc()
    {
        var state = StateWith(Appt(StaffHoa, "Alex Müller"));

        state.SetSearch("   ");

        state.HasSearch.Should().BeFalse();
        state.StaffColumns.Single(c => c.StaffId == StaffHoa).Items.Should().HaveCount(1);
    }
}
