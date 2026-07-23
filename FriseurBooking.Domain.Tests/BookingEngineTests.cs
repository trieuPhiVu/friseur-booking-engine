using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Services;
using FriseurBooking.Domain.Tests.Helpers;
using FriseurBooking.Domain.ValueObjects;
using static FriseurBooking.Domain.Tests.Helpers.BookingTestDataBuilder;

namespace FriseurBooking.Domain.Tests;

public class BookingEngineTests
{
    // ===================================================================================
    // ─── LUẬT 1: PHÒNG THỦ THỜI GIAN QUÁ KHỨ ──────────────────────────────────────────
    // ===================================================================================
    [Theory]
    [InlineData(4, 5, false)]  // i < cutoff -> chặn
    [InlineData(5, 5, false)]  // i == cutoff -> chặn
    [InlineData(6, 5, true)]   // i > cutoff -> hợp lệ
    public void IsSlotValid_Luat1_PhongThuThoiGianQuaKhu_XoayQuanhRanhGioiCutoff(
        int targetBlockIdx, int cutoffBlockIdx, bool expectedResult)
    {
        var timelines = CreateEmptyTimelines();
        var request = BuildRequestCtx(isCutting: true, isChemical: false, svcMins: 30, styMins: 30)
            with { CutoffBlockIdx = cutoffBlockIdx, DaysUntilBooking = 1 };

        Assert.Equal(expectedResult, BookingEngine.IsSlotValid(targetBlockIdx, request, timelines));
    }

    // ===================================================================================
    // ─── LUẬT 2: GIỜ ĐÓNG CỬA ─────────────────────────────────────────────────────────
    // ===================================================================================
    [Theory]
    [InlineData(16, true)]  // vừa khít 20 blocks -> hợp lệ
    [InlineData(17, false)] // tràn biên -> chặn
    public void IsSlotValid_Luat2_QuyTacGioDongCua_KhongChoPhepTranBienNgay(int targetBlockIdx, bool expectedResult)
    {
        var timelines = CreateEmptyTimelines();
        var request = BuildRequestCtx(
            isCutting: false, isChemical: true, svcMins: 60, styMins: 60, cutoffBlockIdx: -1, daysUntilBooking: 1);

        Assert.Equal(expectedResult, BookingEngine.IsSlotValid(targetBlockIdx, request, timelines));
    }

    // ===================================================================================
    // ─── LUẬT 3: KHUNG GIỜ VÀNG (ca siêu lớn) ─────────────────────────────────────────
    // ===================================================================================
    [Theory]
    [InlineData(0, true)]   // đầu ca sáng
    [InlineData(1, false)]  // lửng lơ -> chặn
    [InlineData(4, false)]  // giữa trưa -> chặn
    [InlineData(9, true)]   // đầu ca chiều
    [InlineData(13, true)]  // sát giờ đóng (20-7=13)
    [InlineData(12, false)] // suýt sát -> chặn
    public void IsSlotValid_Luat3_KhungGioVang_CaSieuLonBatBuocXepDungCho(int targetBlockIdx, bool expectedResult)
    {
        var timelines = CreateEmptyTimelines();
        var request = BuildRequestCtx(
            isCutting: false, isChemical: true, maxParallelSlots: 99,
            svcMins: 150, styMins: 60, cutoffBlockIdx: -1, daysUntilBooking: 1);

        Assert.Equal(expectedResult, BookingEngine.IsSlotValid(targetBlockIdx, request, timelines));
    }

    // ===================================================================================
    // ─── TẦNG PER-STAFF: NĂNG LỰC + VA CHẠM THÂN THỢ (thay L4/L5/L6 cũ) ────────────────
    // ===================================================================================

    // 🐞 REGRESSION 11:30: cả 2 thợ đều đang bận (pha sấy) lúc 11:30 -> KHÔNG được nhả slot.
    // Trước đây pool ảo 3 thợ + pha Service không soi tải -> nhả nhầm "Available".
    [Fact]
    public void ValidateSlot_HaiThoDeuBanLuc1130_KhongConAiRanh_PhaiChan()
    {
        // Roster mô phỏng tiệm thật: Hung (cắt) + Mai (hóa chất)
        var roster = Roster(Cap(CutterId, cutting: true), Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);

        // Hung bận 11:00–12:00 (pha sấy) ; Mai bận 10:30–12:00 -> cả 2 kín block 11:30(5) & 12:00(6)? 12:00 free
        MockExistingAppointment(timelines, CutterId, "11:00", svcMins: 60, waitMins: 0, styMins: 0);   // block 4,5
        MockExistingAppointment(timelines, ChemistId, "10:30", svcMins: 90, waitMins: 0, styMins: 0);  // block 3,4,5

        // Khách mới: ca generic 1 tiếng lúc 11:30 (block 5) -> active {5,6}
        int block1130 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("11:30"));
        var request = BuildRequestCtx(isCutting: false, isChemical: false, svcMins: 60, styMins: 0, daysUntilBooking: 1);

        // block 5: cả Hung lẫn Mai đều bận -> không thân nào rảnh trọn {5,6}
        Assert.Equal(ValidationReason.NoCapableStaffFree, BookingEngine.ValidateSlot(block1130, request, timelines));

        // ĐỐI CHỨNG: 12:00 (block 6) cả 2 đều rảnh -> hợp lệ
        int block1200 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("12:00"));
        Assert.Equal(ValidationReason.Valid, BookingEngine.ValidateSlot(block1200, request, timelines));
    }

    // Còn ≥1 thân thợ generic rảnh -> vẫn nhả slot (per-staff, không phải pool đếm tổng).
    [Theory]
    [InlineData(1, ValidationReason.Valid)]              // 1/2 thợ bận -> còn 1 rảnh -> OK
    [InlineData(2, ValidationReason.NoCapableStaffFree)] // 2/2 thợ bận -> hết thân rảnh -> chặn
    public void ValidateSlot_PerStaff_HopLeKhiConItNhat1ThanRanh(int busyStaff, ValidationReason expected)
    {
        var roster = Roster(Cap(GenericId), Cap(Generic2Id));
        var timelines = EmptyTimelines(roster);

        var busyIds = new[] { GenericId, Generic2Id };
        for (int i = 0; i < busyStaff; i++)
            MockExistingAppointment(timelines, busyIds[i], "10:00", svcMins: 30, waitMins: 0, styMins: 30);

        int target = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00"));
        var request = BuildRequestCtx(isCutting: false, isChemical: false, svcMins: 30, styMins: 30);

        Assert.Equal(expected, BookingEngine.ValidateSlot(target, request, timelines));
    }

    // NĂNG LỰC: ca cắt chỉ thợ iscutting nhận; thợ hóa chất rảnh cũng KHÔNG cứu được ca cắt.
    [Fact]
    public void ValidateSlot_CaCat_ChiUngVienCoNangLucCat_DuThoKhacRanh()
    {
        var roster = Roster(Cap(CutterId, cutting: true), Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);

        // Cutter bận 11:00; Chemist rảnh hoàn toàn
        MockExistingAppointment(timelines, CutterId, "11:00", svcMins: 30, waitMins: 0, styMins: 30);

        int block1100 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("11:00"));
        var cutRequest = BuildRequestCtx(isCutting: true, isChemical: false, svcMins: 30, styMins: 30);

        // Cutter bận, Chemist không cắt được -> NoCapableStaffFree (dù Chemist rảnh)
        Assert.Equal(ValidationReason.NoCapableStaffFree, BookingEngine.ValidateSlot(block1100, cutRequest, timelines));
    }

    // NESTING pha Ủ: 1 thợ hóa chất DUY NHẤT vẫn ôm được 2 khách hóa chất lồng nhau (ca 2 rơi vào pha Ủ ca 1).
    [Fact]
    public void ValidateSlot_MotThoHoaChat_CaThuHaiLongVaoPhaU_HopLe()
    {
        var roster = Roster(Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);

        // Ca 1 hóa chất 09:00: service 60' (ô 0,1) + ủ 60' (ô 2,3 RẢNH) + sấy 0
        MockExistingAppointment(timelines, ChemistId, "09:00", svcMins: 60, waitMins: 60, styMins: 0);

        var request = BuildRequestCtx(isCutting: false, isChemical: true, svcMins: 30, styMins: 0);

        // Ca 2 hóa chất 10:00 (block 2) rơi vào pha Ủ của ca 1 -> Mai rảnh -> HỢP LỆ
        int block1000 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00"));
        Assert.Equal(ValidationReason.Valid, BookingEngine.ValidateSlot(block1000, request, timelines));

        // Ca 2' hóa chất 09:00 (block 0) đè lên pha SERVICE của ca 1 -> Mai kẹt -> chặn
        int block0900 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("09:00"));
        Assert.Equal(ValidationReason.NoCapableStaffFree, BookingEngine.ValidateSlot(block0900, request, timelines));
    }

    // ===================================================================================
    // ─── ADMIN TARGETED (kéo-thả vào 1 cột thợ cụ thể) ─────────────────────────────────
    // ===================================================================================

    // Kéo ca CẮT lên cột thợ HÓA CHẤT -> StaffNotCapable.
    [Fact]
    public void ValidateSlot_AdminKeoCaCatLenThoHoaChat_StaffNotCapable()
    {
        var roster = Roster(Cap(CutterId, cutting: true), Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);

        var request = BuildRequestCtx(
            isCutting: true, isChemical: false, svcMins: 30, styMins: 30,
            context: BookingContext.AdminOverride, targetStaffId: ChemistId);

        Assert.Equal(ValidationReason.StaffNotCapable, BookingEngine.ValidateSlot(2, request, timelines));
    }

    // Kéo lên cột thợ ĐÚNG vai nhưng thân đang BẬN -> StaffColumnBusy.
    [Fact]
    public void ValidateSlot_AdminKeoLenCotThoBan_StaffColumnBusy()
    {
        var roster = Roster(Cap(CutterId, cutting: true), Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);
        MockExistingAppointment(timelines, CutterId, "11:00", svcMins: 30, waitMins: 0, styMins: 30);

        int block1100 = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("11:00"));
        var request = BuildRequestCtx(
            isCutting: true, isChemical: false, svcMins: 30, styMins: 30,
            context: BookingContext.AdminOverride, targetStaffId: CutterId);

        Assert.Equal(ValidationReason.StaffColumnBusy, BookingEngine.ValidateSlot(block1100, request, timelines));
    }

    // Kéo lên cột thợ đúng vai + rảnh -> Valid.
    [Fact]
    public void ValidateSlot_AdminKeoLenCotThoDungVaiRanh_Valid()
    {
        var roster = Roster(Cap(CutterId, cutting: true), Cap(ChemistId, chemical: true));
        var timelines = EmptyTimelines(roster);

        var request = BuildRequestCtx(
            isCutting: true, isChemical: false, svcMins: 30, styMins: 30,
            context: BookingContext.AdminOverride, targetStaffId: CutterId);

        Assert.Equal(ValidationReason.Valid, BookingEngine.ValidateSlot(2, request, timelines));
    }

    // ===================================================================================
    // ─── AUTO-GÁN THỢ (online) ─────────────────────────────────────────────────────────
    // ===================================================================================
    [Fact]
    public void SelectLeastLoadedFreeStaff_ChonThoRanh_KhiMotThoDaBan()
    {
        var roster = Roster(Cap(GenericId), Cap(Generic2Id));
        var timelines = EmptyTimelines(roster);
        // GenericId bận 10:00 -> chỉ Generic2Id rảnh
        MockExistingAppointment(timelines, GenericId, "10:00", svcMins: 30, waitMins: 0, styMins: 30);

        int target = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00"));
        var request = BuildRequestCtx(isCutting: false, isChemical: false, svcMins: 30, styMins: 30);

        Assert.Equal(Generic2Id, BookingEngine.SelectLeastLoadedFreeStaff(target, request, timelines));
    }

    [Fact]
    public void SelectLeastLoadedFreeStaff_KhongThoNaoRanh_TraNull()
    {
        var roster = Roster(Cap(GenericId));
        var timelines = EmptyTimelines(roster);
        MockExistingAppointment(timelines, GenericId, "10:00", svcMins: 30, waitMins: 0, styMins: 30);

        int target = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00"));
        var request = BuildRequestCtx(isCutting: false, isChemical: false, svcMins: 30, styMins: 30);

        Assert.Null(BookingEngine.SelectLeastLoadedFreeStaff(target, request, timelines));
    }

    // ===================================================================================
    // ─── LUẬT 7: CHỐNG PHÂN MẢNH (occupancy gộp qua AnyBusy) ───────────────────────────
    // ===================================================================================
    [Theory]
    [InlineData("10001000000000000000", 2, false)]
    [InlineData("10000100000000000000", 3, true)]
    [InlineData("10010000000000000000", 1, true)]
    [InlineData("10001000000000000000", 1, false)]
    [InlineData("10000100000000000000", 1, true)]
    [InlineData("00010000000000000000", 1, true)]
    [InlineData("00001000000000000000", 2, true)]
    public void IsSlotValid_Luat7_ChongPhanManhLich_TrietTieuLoHongBaMuoiPhutChet(
        string pattern, int targetBlockIdx, bool expectedResult)
    {
        var timelines = SingleStaffPattern(pattern);
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false, svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1);

        Assert.Equal(expectedResult, BookingEngine.IsSlotValid(targetBlockIdx, request, timelines));
    }

    // ===================================================================================
    // ─── LUẬT 8: PHÒNG THỦ CA LỚN TỪ XA ────────────────────────────────────────────────
    // ===================================================================================
    [Theory]
    [InlineData(4, 5, "10000000010000000000", 30, false)] // ca nhỏ, đặt trước 5 ngày, giữa khoảng mênh mông -> chặn
    [InlineData(4, 1, "10000000010000000000", 30, true)]  // ca nhỏ, sát ngày -> linh hoạt -> qua
    [InlineData(4, 5, "11110000000011110000", 60, true)]  // ca lớn (4 blocks), trước 5 ngày -> không bị luật ca nhỏ -> qua
    public void IsSlotValid_Luat8_PhongThuCaLonTuXa_KhongChoCaNhoPhaNatKhoangTrongLon(
        int targetBlockIdx, int daysUntilBooking, string pattern, int minsEachPhase, bool expectedResult)
    {
        var timelines = SingleStaffPattern(pattern);
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: minsEachPhase, styMins: minsEachPhase, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: daysUntilBooking);

        Assert.Equal(expectedResult, BookingEngine.IsSlotValid(targetBlockIdx, request, timelines));
    }

    // ===================================================================================
    // ─── TICKET 03A: ADMIN OVERRIDE THẢ LỎNG L3/L7/L8, GIỮ HARD CONSTRAINT ─────────────
    // ===================================================================================
    [Theory]
    [InlineData(BookingContext.SelfBooking, false)]  // Online: L7 chặn dead-gap
    [InlineData(BookingContext.AdminOverride, true)] // Admin: toàn quyền lấp
    public void ValidateSlot_Luat7DeadGap_ChiChanKhachOnline_KhongChanAdmin(
        BookingContext context, bool expectedValid)
    {
        var timelines = SingleStaffPattern("10001000000000000000");
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false, svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1, context: context);

        Assert.Equal(expectedValid, BookingEngine.IsSlotValid(2, request, timelines));
    }

    [Theory]
    [InlineData(BookingContext.SelfBooking, ValidationReason.GoldenHourViolation)]
    [InlineData(BookingContext.AdminOverride, ValidationReason.Valid)]
    public void ValidateSlot_Luat3GoldenHour_ChiApKhachOnline(BookingContext context, ValidationReason expected)
    {
        var timelines = CreateEmptyTimelines();
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 210, waitMins: 0, styMins: 0, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1, context: context);

        Assert.Equal(expected, BookingEngine.ValidateSlot(1, request, timelines));
    }

    [Theory]
    [InlineData(BookingContext.SelfBooking, false)]
    [InlineData(BookingContext.AdminOverride, true)]
    public void ValidateSlot_Luat8FarFutureBigGap_ChiChanKhachOnline(BookingContext context, bool expectedValid)
    {
        var timelines = SingleStaffPattern("10000000010000000000");
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false, svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 5, context: context);

        Assert.Equal(expectedValid, BookingEngine.IsSlotValid(4, request, timelines));
    }

    // HARD CONSTRAINT vẫn sống với Admin: kéo lên cột thợ đang bận -> chặn StaffColumnBusy.
    [Fact]
    public void ValidateSlot_Admin_VanBiChanKhiThanThoBan()
    {
        var roster = Roster(Cap(CutterId, cutting: true));
        var timelines = EmptyTimelines(roster);
        MockExistingAppointment(timelines, CutterId, "09:00", svcMins: 30, waitMins: 0, styMins: 0); // block 0 bận

        var request = BuildRequestCtx(
            isCutting: true, isChemical: false, svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1,
            context: BookingContext.AdminOverride, targetStaffId: CutterId);

        Assert.Equal(ValidationReason.StaffColumnBusy, BookingEngine.ValidateSlot(0, request, timelines));
    }

    // Cutoff quá khứ chặn cả Admin (Hard Constraint).
    [Fact]
    public void ValidateSlot_Admin_VanBiChanCutoffQuaKhu()
    {
        var timelines = CreateEmptyTimelines();
        var request = BuildRequestCtx(
            isCutting: false, isChemical: false, svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: 5, daysUntilBooking: 0, context: BookingContext.AdminOverride);

        Assert.Equal(ValidationReason.PastCutoff, BookingEngine.ValidateSlot(3, request, timelines));
    }
}
