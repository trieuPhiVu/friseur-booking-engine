using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Services;
using FriseurBooking.Domain.Tests.Helpers;
using static FriseurBooking.Domain.Tests.Helpers.BookingTestDataBuilder;

namespace FriseurBooking.Domain.Tests;

public class BookingTimelineBuilderTests
{
    [Fact]
    public void BuildTimelines_DonTaiVaoDungTungThoTheoStaffId_PhaURanh()
    {
        // ARRANGE: 2 thợ THẬT + 2 ca cũ gán cho từng người
        var roster = Roster(Cap(ChemistId, chemical: true), Cap(CutterId, cutting: true));

        var existing = new List<AppointmentTimeData>
        {
            // Chemist: hóa chất 09:00 — service 60' (ô 0,1) + ủ 30' (ô 2, RẢNH) + sấy 30' (ô 3)
            Appt(ChemistId, "09:00", svcMins: 60, waitMins: 30, styMins: 30, chemical: true),
            // Cutter: cắt 09:30 — service 30' (ô 1) + sấy 30' (ô 2)
            Appt(CutterId, "09:30", svcMins: 30, waitMins: 0, styMins: 30, cutting: true),
        };

        // ACT
        var ctx = BookingEngine.BuildTimelines(existing, roster);

        // ASSERT: mỗi thợ có timeline RIÊNG, không cộng gộp
        var chemist = ctx.Staff.First(s => s.StaffId == ChemistId).Busy;
        var cutter = ctx.Staff.First(s => s.StaffId == CutterId).Busy;

        // Chemist: bận ô 0,1 (service) + ô 3 (sấy); ô 2 là pha Ủ -> RẢNH
        Assert.Equal(1, chemist[0]);
        Assert.Equal(1, chemist[1]);
        Assert.Equal(0, chemist[2]);
        Assert.Equal(1, chemist[3]);
        Assert.Equal(0, chemist[4]);

        // Cutter: bận ô 1 (cắt) + ô 2 (sấy)
        Assert.Equal(0, cutter[0]);
        Assert.Equal(1, cutter[1]);
        Assert.Equal(1, cutter[2]);
        Assert.Equal(0, cutter[3]);

        // AnyBusy gộp đúng cho L7/L8: ô 2 có cutter đang sấy -> bận
        Assert.True(ctx.AnyBusy(2));
        Assert.False(ctx.AnyBusy(4));
    }

    [Fact]
    public void BuildTimelines_CaWartelisteChuaGaningtho_ChiemMotThanThoHopVai()
    {
        // ARRANGE: roster 2 thợ; 1 ca hóa chất CHƯA gán thợ (Guid.Empty)
        var roster = Roster(Cap(ChemistId, chemical: true), Cap(CutterId, cutting: true));
        var existing = new List<AppointmentTimeData>
        {
            Appt(Guid.Empty, "09:00", svcMins: 60, waitMins: 0, styMins: 30, chemical: true),
        };

        // ACT
        var ctx = BookingEngine.BuildTimelines(existing, roster);

        // ASSERT: ca hóa chất chưa gán phải chiếm thân THỢ HÓA CHẤT (Chemist), không đụng Cutter
        var chemist = ctx.Staff.First(s => s.StaffId == ChemistId).Busy;
        var cutter = ctx.Staff.First(s => s.StaffId == CutterId).Busy;

        Assert.Equal(1, chemist[0]);
        Assert.Equal(1, chemist[1]);
        Assert.Equal(0, cutter[0]);
        Assert.Equal(0, cutter[1]);
    }

    [Fact]
    public void BuildTimelines_CaHenTranBienNgay_PhaiTuVeAnToanKhongCrashLoiMang()
    {
        // ARRANGE: một ca hẹn đặt sát cuối ngày, kéo dài lố qua biên (vượt 20 blocks)
        var roster = Roster(Cap(CutterId, cutting: true));
        var edge = new List<AppointmentTimeData>
        {
            Appt(CutterId, "18:00", svcMins: 60, waitMins: 0, styMins: 180, cutting: true),
        };

        // ACT & ASSERT: không được crash IndexOutOfRange
        var exception = Record.Exception(() => BookingEngine.BuildTimelines(edge, roster));
        Assert.Null(exception);
    }

    [Fact]
    public void BuildTimelines_RosterRong_KhongCrash_TraVeKhongThoNao()
    {
        var ctx = BookingEngine.BuildTimelines(new List<AppointmentTimeData>(), Array.Empty<StaffCapability>());
        Assert.Empty(ctx.Staff);
        Assert.False(ctx.AnyBusy(0));
    }
}
