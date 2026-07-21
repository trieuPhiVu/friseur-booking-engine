using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Services;
using FriseurBooking.Domain.Tests.Helpers;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Tests;

public class BookingEngineTests
{
    [Theory]
    // Quá khứ hẳn (i < cutoff) -> Phải chặn (false)
    [InlineData(4, 5, false)]
    // Ngay ranh giới khóa sổ (i == cutoff) -> Phải chặn (false)
    [InlineData(5, 5, false)]
    // Vừa chớm qua tương lai (i > cutoff) -> Phải hợp lệ (true)
    [InlineData(6, 5, true)]
    public void IsSlotValid_Luat1_PhongThuThoiGianQuaKhu_XoayQuanhRanhGioiCutoff(
        int targetBlockIdx,
        int cutoffBlockIdx,
        bool expectedResult)
    {
        // ARRANGE: Tạo môi trường trống hoàn toàn, không có tải cũ
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // Dựng ca nhỏ tiêu chuẩn (2 blocks) để không bao giờ bị dính Luật 2 (Tràn ngày) hay Luật 3 (Giờ vàng)
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: true,
            isChemical: false,
            svcMins: 30,
            styMins: 30
        );

        // Ép cấu hình Cutoff theo từng ca test độc lập, đặt DaysUntilBooking = 1 để né Luật 8
        var strictRequest = request with
        {
            CutoffBlockIdx = cutoffBlockIdx,
            DaysUntilBooking = 1
        };

        // ACT: Thực thi
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, strictRequest, timelines);

        // ASSERT: Đo lường chuẩn xác từng block
        Assert.Equal(expectedResult, actualResult);
    }

    [Theory]
    [InlineData(16, true)] // TC04_L2: Đặt lúc i=16, vừa khít 20 blocks -> Hợp lệ (True)
    [InlineData(17, false)] // TC03_L2: Đặt lúc i=17, tổng block lên 21 -> Tràn giờ, chặn (False)
    public void IsSlotValid_Luat2_QuyTacGioDongCua_KhongChoPhepTranBienNgay(int targetBlockIdx, bool expectedResult)
    {
        // ARRANGE
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // Tạo ca dịch vụ dài 4 blocks (Tổng cộng 120 phút = 60p dịch vụ + 60p sấy)
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: true,
            svcMins: 60,
            styMins: 60,
            cutoffBlockIdx: -1, // Vô hiệu hóa Luật 1
            daysUntilBooking: 1 // Vô hiệu hóa Luật 8
        );

        // ACT
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT
        Assert.Equal(expectedResult, actualResult);
    }

    [Theory]
    [InlineData(0, true)] // Đầu ca sáng -> Hợp lệ
    [InlineData(1, false)] // Lửng lơ ca sáng -> Chặn
    [InlineData(4, false)] // Giữa giờ trưa -> Chặn
    [InlineData(9, true)] // Đầu ca chiều -> Hợp lệ
    [InlineData(13, true)] // Sát rạt giờ đóng cửa (20 - 7 = 13) -> Hợp lệ
    [InlineData(12, false)] // Suýt soát sát giờ đóng cửa -> Chặn
    public void IsSlotValid_Luat3_KhungGioVang_CaSieuLonBatBuocXepDungCho(int targetBlockIdx, bool expectedResult)
    {
        // ARRANGE
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // Tạo ca siêu lớn dài đúng 7 blocks (210 phút = 150p dịch vụ hóa chất + 60p sấy)
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: true,
            maxParallelSlots: 99, // Cho max tải hóa chất để cô lập, chỉ test mỗi Luật 3
            svcMins: 150,
            styMins: 60,
            cutoffBlockIdx: -1,
            daysUntilBooking: 1
        );

        // ACT
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT
        Assert.Equal(expectedResult, actualResult);
    }

    [Theory]
    [InlineData(1, true)] // TC07_L4_Pass: Đã có 1 ca, thêm 1 ca mới nữa là 2 (bằng giới hạn) -> Qua!
    [InlineData(2, false)] // TC07_L4_Fail: Đã có sẵn 2 ca, ca mới đòi nhét vô nữa là thành 3 -> Chặn đứng!
    public void IsSlotValid_Luat4_TaiHoaChatSongSong_KhongChonCaVuotQuaGioiHan(
        int existingChemicalAppointments,
        bool expectedResult)
    {
        // ARRANGE: 1. Khởi tạo một Timeline trống hoàn toàn
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // 2. Dùng vòng lặp bồi sẵn số lượng ca hóa chất cũ vào khung giờ "10:00"
        // Mỗi ca cũ tốn 60 phút dịch vụ (2 blocks), không chờ, 30 phút sấy.
        for (int i = 0; i < existingChemicalAppointments; i++)
        {
            BookingTestDataBuilder.MockExistingAppointment(
                timelines,
                startTimeStr: "10:00",
                svcMins: 60,
                waitMins: 0,
                styMins: 30,
                isCutting: false,
                isChemical: true // Bơm tải vào mảng ChemicalTimeLine
            );
        }

        // 3. Tạo Request cho khách mới: Đòi làm hóa chất (Cấu hình tối đa song song là 2 ca)
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: true,
            maxParallelSlots: 2, // Ngưỡng chặn của tiệm
            svcMins: 60, // Pha đầu tốn 2 blocks (sẽ quét qua block index 2 và 3)
            styMins: 30,
            cutoffBlockIdx: -1,
            daysUntilBooking: 1
        );

        // Vị trí đặt lịch: Khách mới đòi đặt lúc "10:00" (tương ứng với block index 2)
        int targetBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00"));

        // ACT: Thực thi quét logic
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT: Xác thực ranh giới tải hóa chất
        Assert.Equal(expectedResult, actualResult);
    }

    [Theory]
    [InlineData(false, true)] // TC08_L5_Pass: Tiệm không có ai cắt tóc lúc đó -> Cho đặt lịch (True)
    [InlineData(true, false)] // TC08_L5_Fail: Đã có sẵn 1 ca cắt tóc trùng giờ -> Chặn đứng liền (False)
    public void IsSlotValid_Luat5_TaiCatTocDocQuyen_KhongChoPhepCaCatTocTrungNhau(
        bool hasExistingCuttingApp,
        bool expectedResult)
    {
        // ARRANGE: 1. Khởi tạo một Timeline trống hoàn toàn
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // 2. Nếu kịch bản yêu cầu bận, bơm ngay 1 ca cắt tóc cũ vào khung giờ "11:00"
        if (hasExistingCuttingApp)
        {
            BookingTestDataBuilder.MockExistingAppointment(
                timelines,
                startTimeStr: "11:00",
                svcMins: 30, // Tốn 1 block dịch vụ
                waitMins: 0,
                styMins: 30,
                isCutting: true, // Bơm tải vào mảng CuttingTimeLine
                isChemical: false
            );
        }

        // 3. Tạo Request cho khách mới: Đòi cắt tóc
        // Cố tình chỉnh maxParallelSlots = 99 để chứng minh Luật 5 không bị lung lay bởi cấu hình hệ thống
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: true,
            isChemical: false,
            svcMins: 30,
            styMins: 30,
            cutoffBlockIdx: -1,
            daysUntilBooking: 1
        );

        // Vị trí đặt lịch: Khách mới cũng đòi nhảy vô lúc "11:00" (Block index 4)
        int targetBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("11:00"));

        // ACT
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT
        Assert.Equal(expectedResult, actualResult);
    }

    [Theory]
    [InlineData(2, true)] // TC09_L6_Pass: Đang có 2 khách sấy, thêm ca này nữa là 3 (vừa đủ thợ) -> Qua!
    [InlineData(3, false)] // TC09_L6_Fail: Đã có 3 khách sấy, ca này đòi sấy nữa thành 4 -> Chặn đứng!
    public void IsSlotValid_Luat6_NutThatCoChaiPhaSay_KhongChoDatLichKhiHetNhanSuSayToc(
        int existingStaffLoadAtStylingBlock,
        bool expectedResult)
    {
        // ARRANGE: 1. Khởi tạo một Timeline trống hoàn toàn
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // Khách mới đặt lúc 10:00 (Block index 2)
        // Cấu hình ca mới: 2 blocks dịch vụ (10:00 - 11:00), 1 block chờ (11:00 - 11:30)
        // Pha sấy tóc sẽ nằm ở block index 5 (lúc 11:30 - 12:00)
        int targetBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse("10:00")); // Index 2
        int serviceBlocks = 2;
        int waitingBlocks = 1;
        int stylingBlocks = 1;

        int expectedStylingBlockIdx = targetBlockIdx + serviceBlocks + waitingBlocks; // Index 5

        // 2. Ép tải tổng hợp (StaffTimeLine) tại chính xác block sấy tóc (Index 5) để giả lập số người đang bận
        timelines.StaffTimeLine[expectedStylingBlockIdx] = existingStaffLoadAtStylingBlock;

        // Giả lập hờ một hằng số số thợ trên ca (Nếu hệ thống đang đọc từ class SalonConfigConstants = 3)
        // Ở đây mình test với giả định SalonConfigConstants.TotalStaffOnShift đang là 3.

        // 3. Tạo Request cho khách mới từ số phút tương ứng
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: false,
            svcMins: 60, // 2 blocks
            waitMins: 30, // 1 block
            styMins: 30, // 1 block
            cutoffBlockIdx: -1,
            daysUntilBooking: 1
        );

        // ACT: Thực thi logic quét RAM
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT: Xác thực xem hệ thống có nhìn ra cái bẫy quá tải ở pha sấy hay không
        Assert.Equal(expectedResult, actualResult);
    }

    [Fact]
    public void IsSlotValid_Luat6_PhaSayVuotQuáBienNgay_PhaiTraVeFalseVaKhongBiCrash()
    {
        // ARRANGE: Khởi tạo timeline trống
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        // Khách đặt lịch ở block 18 (Sát giờ đóng cửa)
        int targetBlockIdx = 20;
        
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: false,
            svcMins: 30,
            styMins: 30,
            bufMins: 0,
            cutoffBlockIdx: -1,
            daysUntilBooking: 1 // Đặt bằng 1 để né Luật 8 từ xa
        );
        // ACT & ASSERT: Chạy thử xem hệ thống có tự vệ được không hay là văng exception
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // Phải trả về false an toàn
        Assert.False(actualResult);
    }

    [Fact]
    public void IsSlotValid_Luat6_NghenCoChaiKep_MotTrongCacBlockSayBiFull_PhaiChanDung()
    {
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        int targetBlockIdx = 2; // Đặt lúc 10:00
        
        // GIẢ LẬP BẪY: 
        timelines.StaffTimeLine[3] = 0; // Ô sấy đầu tiên: Tiệm trống trơn (Hợp lệ)
        timelines.StaffTimeLine[4] = 3; // Ô sấy thứ hai: Đã có 3 khách đang sấy (Full thợ!)

        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false,
            isChemical: false,
            svcMins: 30,
            styMins: 60,
            cutoffBlockIdx: -1,
            daysUntilBooking: 1 // Đặt bằng 1 để né Luật 8 từ xa
        );

        // ACT
        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);

        // ASSERT: Dù ô đầu có rảnh nhưng ô sau bị nghẽn thì vẫn phải chặn!
        Assert.False(actualResult);
    }
    
    // ===================================================================================
    // ─── LUẬT 7: QUY TẮC PHÒNG CHỐNG PHÂN MẢNH LỊCH (ĐÃ GIA CỐ CÁC CASE BIÊN) ───────────
    // ===================================================================================
    [Theory]
    // --- KHẢO SÁT PHÂN MẢNH PHÍA TRƯỚC (BEFORE) ---
    [InlineData("10001000000000000000", 2, false)] // Lỗ hổng 1 block chết ở index 1 -> Chặn!
    [InlineData("10000100000000000000", 3, true)]  // Lỗ hổng 2 blocks (vừa ca cắt khác) -> Qua!
    
    // --- KHẢO SÁT PHÂN MẢNH PHÍA SAU (AFTER) ---
    [InlineData("10010000000000000000", 1, true)]  // Phía sau khít rịt index 3 bận -> Qua!
    [InlineData("10001000000000000000", 1, false)] // Lỗ hổng 1 block chết ở index 3 -> Chặn!
    [InlineData("10000100000000000000", 1, true)]  // Lỗ hổng 2 blocks phía sau -> Qua!

    // --- CASE BIÊN RÌA NGÀY (CRITICAL EDGE CASES) ---
    // Đặt vào ô 1,2. Ô 0 trống chạm biên đầu ngày (không bị kẹp thịt giữa 2 ca bận) 
    // -> Vẫn HỢP LỆ hoàn hảo! -> Phải trả về TRUE
    [InlineData("00010000000000000000", 1, true)]
    [InlineData("00001000000000000000", 2, true)]  // Đặt vào ô 2,3. Ô 0,1 trống chạm biên -> Qua!
    public void IsSlotValid_Luat7_ChongPhanManhLich_TrietTieuLoHongBaMuoiPhutChet(
        string staffTimelinePattern,
        int targetBlockIdx,
        bool expectedResult)
    {
        var timelines = new TimeLinesCtx(
            StaffTimeLine: BookingTestDataBuilder.CreateTimelineFromPattern(staffTimelinePattern),
            ChemicalTimeLine: new int[20],
            CuttingTimeLine: new int[20]
        );

        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 30, styMins: 30, bufMins: 0, // Ép cứng bufMins = 0 để chống lệch block
            cutoffBlockIdx: -1, daysUntilBooking: 1 // Đặt bằng 1 để né Luật 8
        );

        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);
        Assert.Equal(expectedResult, actualResult);
    }
    
    // ===================================================================================
    // ─── LUẬT 8: PHÒNG THỦ CA LỚN TỪ XA (LUẬT CUỐI CÙNG CHIẾN LƯỢC) ─────────────────────
    // ===================================================================================
    [Theory]
    // Ca nhỏ (2 blocks), đặt trước 5 ngày, lọt vào giữa khoảng trống mênh mông 8 blocks -> Phải CHẶN (False)
    [InlineData(4, 5, "10000000010000000000", false)] 
    // Ca nhỏ (2 blocks), đặt sát ngày (đột xuất trước 1 ngày) -> Được phép linh hoạt nhảy vào -> QUA (True)
    [InlineData(4, 1, "10000000010000000000", true)]  
    // Ca lớn (4 blocks = 2 tiếng), đặt trước 5 ngày -> Không bị áp dụng luật phòng thủ ca nhỏ -> QUA (True)
    [InlineData(4, 5, "11110000000011110000", true)]  
    public void IsSlotValid_Luat8_PhongThuCaLonTuXa_KhongChoCaNhoPháNatKhoangTrongLon(
        int targetBlockIdx,
        int daysUntilBooking,
        string staffTimelinePattern,
        bool expectedResult)
    {
        var timelines = new TimeLinesCtx(
            StaffTimeLine: BookingTestDataBuilder.CreateTimelineFromPattern(staffTimelinePattern),
            ChemicalTimeLine: new int[20],
            CuttingTimeLine: new int[20]
        );

        // Cấu hình linh hoạt theo từng ca test
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: targetBlockIdx == 4 && expectedResult && daysUntilBooking == 5 ? 60 : 30, // Ca lớn 60p dịch vụ hoặc ca nhỏ 30p
            styMins: targetBlockIdx == 4 && expectedResult && daysUntilBooking == 5 ? 60 : 30, // Ca lớn 60p sấy hoặc ca nhỏ 30p
            bufMins: 0,
            cutoffBlockIdx: -1,
            daysUntilBooking: daysUntilBooking
        );

        bool actualResult = BookingEngine.IsSlotValid(targetBlockIdx, request, timelines);
        Assert.Equal(expectedResult, actualResult);
    }

    // ===================================================================================
    // ─── TICKET 03A: PHÂN LẬP BỐI CẢNH — ADMIN OVERRIDE THẢ LỎNG L3/L7/L8 ──────────────
    // ===================================================================================

    // Cùng 1 fixture "lỗ hổng 30' chết": KHÁCH ONLINE bị Luật 7 chặn, nhưng ADMIN được lấp gap tự do.
    [Theory]
    [InlineData(BookingContext.SelfBooking, false)]   // Online: L7 chặn dead-gap
    [InlineData(BookingContext.AdminOverride, true)]   // Admin: toàn quyền lấp -> QUA
    public void ValidateSlot_Luat7DeadGap_ChiChanKhachOnline_KhongChanAdmin(
        BookingContext context, bool expectedValid)
    {
        var timelines = new TimeLinesCtx(
            StaffTimeLine: BookingTestDataBuilder.CreateTimelineFromPattern("10001000000000000000"),
            ChemicalTimeLine: new int[20],
            CuttingTimeLine: new int[20]);

        // Đặt vào ô 2 -> để lại đúng ô 1 chết kẹp giữa ca bận ở ô 0 (L7 online sẽ chặn)
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1, context: context);

        Assert.Equal(expectedValid, BookingEngine.IsSlotValid(2, request, timelines));
    }

    // Ca ≥3.5h (7 blocks) đặt GIỮA ngày (ô 1, ngoài khung vàng 0/9/13): Online dính L3, Admin bỏ qua.
    [Theory]
    [InlineData(BookingContext.SelfBooking, ValidationReason.GoldenHourViolation)]
    [InlineData(BookingContext.AdminOverride, ValidationReason.Valid)]
    public void ValidateSlot_Luat3GoldenHour_ChiApKhachOnline(
        BookingContext context, ValidationReason expected)
    {
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 210, waitMins: 0, styMins: 0, bufMins: 0, // 7 service blocks -> TotalBlocks = 7
            cutoffBlockIdx: -1, daysUntilBooking: 1, context: context);

        Assert.Equal(expected, BookingEngine.ValidateSlot(1, request, timelines));
    }

    // Ca nhỏ đặt trước 5 ngày nhảy vào giữa khoảng trống mênh mông: Online dính L8, Admin bỏ qua.
    [Theory]
    [InlineData(BookingContext.SelfBooking, false)]
    [InlineData(BookingContext.AdminOverride, true)]
    public void ValidateSlot_Luat8FarFutureBigGap_ChiChanKhachOnline(
        BookingContext context, bool expectedValid)
    {
        var timelines = new TimeLinesCtx(
            StaffTimeLine: BookingTestDataBuilder.CreateTimelineFromPattern("10000000010000000000"),
            ChemicalTimeLine: new int[20],
            CuttingTimeLine: new int[20]);

        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 5, context: context);

        Assert.Equal(expectedValid, BookingEngine.IsSlotValid(4, request, timelines));
    }

    // HARD CONSTRAINT vẫn sống với Admin: pha sấy đụng pool 3 thợ -> chặn kèm lý do StaffPoolFull.
    [Fact]
    public void ValidateSlot_Admin_VanBiChanCapacity_KhiHetNhanSuSay()
    {
        var timelines = new TimeLinesCtx(
            StaffTimeLine: BookingTestDataBuilder.CreateTimelineFromPattern("03000000000000000000"), // ô sấy (index 1) đã kín 3 thợ
            ChemicalTimeLine: new int[20],
            CuttingTimeLine: new int[20]);

        // svc 30' (ô 0) + sấy 30' (ô 1 — đang full) -> Admin vẫn phải chặn
        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: -1, daysUntilBooking: 1, context: BookingContext.AdminOverride);

        Assert.Equal(ValidationReason.StaffPoolFull, BookingEngine.ValidateSlot(0, request, timelines));
    }

    // Cutoff quá khứ chặn cả Admin (Hard Constraint), trả đúng lý do PastCutoff.
    [Fact]
    public void ValidateSlot_Admin_VanBiChanCutoffQuaKhu()
    {
        var timelines = BookingTestDataBuilder.CreateEmptyTimelines();

        var request = BookingTestDataBuilder.BuildRequestCtx(
            isCutting: false, isChemical: false,
            svcMins: 30, styMins: 30, bufMins: 0,
            cutoffBlockIdx: 5, daysUntilBooking: 0, context: BookingContext.AdminOverride);

        Assert.Equal(ValidationReason.PastCutoff, BookingEngine.ValidateSlot(3, request, timelines));
    }
}