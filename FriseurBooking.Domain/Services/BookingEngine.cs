using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Services;

public static class BookingEngine
{
    // Alias nội bộ TRỎ THẲNG về nguồn chân lý duy nhất -> đổi quy mô lưới chỉ sửa 1 nơi (chống drift).
    private const int TotalBlocksInDay = SalonConfigConstants.TotalBlocksInDay;

    /// <summary>
    /// PHƯƠNG THỨC LÕI: Mô hình hóa danh sách lịch hẹn cũ thành Bản đồ mật độ tải trên RAM.
    /// Giúp cô lập dữ liệu và tăng tốc độ xử lý cho các thuật toán quét tìm slot trống phía sau.
    /// </summary>
    /// <param name="existingAppointments">Danh sách lịch hẹn cũ của thợ trong ngày (Chỉ đọc để phòng thủ Side-Effect)</param>
    /// <returns>Bộ đôi mảng Timeline: Tải tổng hợp của thợ và Tải sử dụng hóa chất độc lập</returns>
    public static (int[] StaffTimeLine, int[] ChemicalTimeLine, int[] CuttingTimeLine) BuildTimelines(
        IReadOnlyList<AppointmentTimeData> existingAppointments)
    {
        int[] staffTimeLine = new int[TotalBlocksInDay];
        int[] chemicalTimeLine = new int[TotalBlocksInDay];
        int[] cuttingTimeLine = new int[TotalBlocksInDay];
        
        foreach (var appointment in existingAppointments)
        {
            var segment = AppointmentTimeSegment.CreateFromDateTimeBounds(
                appointment.StartTime,
                appointment.ServiceEnd,
                appointment.WaitingEnd,
                appointment.EndTime);

            int startBlock = AppointmentTimeSegment.ConvertTimeToBlockIndex(appointment.StartTime);

            // Đánh dấu bận cho Pha Đầu (Thực hiện kỹ thuật / Vào thuốc)
            for (int b = 0; b < segment.ServiceBlocks; b++)
            {
                int currentIdx = startBlock + b;
                if (currentIdx < TotalBlocksInDay)
                {
                    staffTimeLine[currentIdx]++;

                    // Nếu là dịch vụ hóa chất, ghi nhận tải vào timeline hóa chất độc lập
                    if (appointment.IsChemical)
                    {
                        chemicalTimeLine[currentIdx]++;
                    }
                    
                    // Nếu là dịch vụ cắt toc, ghi nhận tải vào timeline cutting
                    if (appointment.IsCutting)
                    {
                        cuttingTimeLine[currentIdx]++;
                    }
                }
            }

            // Đánh dấu bận cho Pha Cuối (Hoàn thiện / Sấy tạo kiểu)
            int stylingStart = startBlock + segment.ServiceBlocks + segment.WaitingBlocks;
            for (int b = 0; b < segment.StylingBlocks; b++)
            {
                int currentIdx = stylingStart + b;
                if (currentIdx < TotalBlocksInDay)
                {
                    staffTimeLine[currentIdx]++;
                }
            }
        }
        return (staffTimeLine, chemicalTimeLine, cuttingTimeLine);
    }
    
    
    /// <summary>
    /// Xác định một ô Index (i) cụ thể có đủ điều kiện để kích hoạt lịch hẹn mới hay không.
    /// Wrapper mỏng cho <see cref="ValidateSlot"/> — giữ chữ ký bool cho các call-site chỉ cần Đúng/Sai
    /// (quét slot trống, test regression). Cần LÝ DO cụ thể (map Error / tooltip) thì gọi thẳng ValidateSlot.
    /// </summary>
    public static bool IsSlotValid(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
        => ValidateSlot(i, requestCtx, timeline) == ValidationReason.Valid;

    /// <summary>
    /// PHƯƠNG THỨC CHÂN LÝ: trả về <see cref="ValidationReason"/> cho ô Index (i).
    /// Hard Constraint (L1, L2, L4/5/6) áp MỌI bối cảnh; các luật xếp mềm (L3 Golden Hour,
    /// L7/L8 chống phân mảnh) CHỈ áp cho <see cref="BookingContext.SelfBooking"/> —
    /// Admin drag&drop được thả lỏng để toàn quyền dời ca / lấp gap.
    /// </summary>
    public static ValidationReason ValidateSlot(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
    {
        bool isSelfBooking = requestCtx.Context == BookingContext.SelfBooking;

        // LUẬT 1: Phòng thủ thời gian quá khứ (Tránh việc đặt lịch gối đầu vào khung giờ đã trôi qua trong ngày)
        if (i <= requestCtx.CutoffBlockIdx) return ValidationReason.PastCutoff;

        // LUẬT 2: Quy tắc giờ đóng cửa (Tổng số block cần thiết của toàn ca không được vượt biên giới hạn ngày)
        if (i + requestCtx.NewServiceSegment.TotalBlocks > TotalBlocksInDay) return ValidationReason.AfterClosingTime;

        int latestValidBlockIdx = TotalBlocksInDay - requestCtx.NewServiceSegment.TotalBlocks;

        // LUẬT 3 (CHỈ KHÁCH ONLINE): Quy tắc khung giờ vàng (Ca siêu lớn >= 3.5 tiếng bắt buộc phải đặt vào đầu ca sáng, đầu ca chiều hoặc sát giờ đóng cửa để tránh nát lịch)
        if (isSelfBooking &&
            requestCtx.NewServiceSegment.TotalBlocks >= SalonConfigConstants.GoldenHourThresholdBlocks &&
            i != SalonConfigConstants.MorningAnchorBlock && i != SalonConfigConstants.AfternoonAnchorBlock &&
            i != latestValidBlockIdx)
            return ValidationReason.GoldenHourViolation;

        // ==========================================
        // ⚔️ TẦNG 2: KIỂM TRA GIỚI HẠN TẢI THEO TỪNG PHÂN LÔ TAY NGHỀ (Hard Constraint - áp cả Admin)
        // ==========================================

        // LUẬT 4 & 5: Kiểm tra tải pha đầu (Thực hiện kỹ thuật / Vào thuốc / Cắt tóc)
        for (int s = 0; s < requestCtx.NewServiceSegment.ServiceBlocks; s++)
        {
            int targetIdx = i + s;

            // B. Nếu là dịch vụ hóa chất, check xem có vượt quá giới hạn bôi thuốc song song không
            if (requestCtx.ServiceTimeConfig.IsChemical &&
                timeline.ChemicalTimeLine[targetIdx] >= requestCtx.ServiceTimeConfig.MaxParallelSlots)
                return ValidationReason.ChemicalLaneFull;

            // C. Cắt thì muôn đời Anh Chủ chỉ gánh được 1 đầu! Không xài MaxParallelSlots ở đây.
            if (requestCtx.ServiceTimeConfig.IsCutting &&
                timeline.CuttingTimeLine[targetIdx] >= 1)
                return ValidationReason.CuttingLaneFull;
        }

        // LUẬT 6: Kiểm tra giới hạn tải pha cuối (Sấy tạo kiểu / Hoàn thiện)
        // Khúc này 3 người bọc lót tốt -> Chỉ check xem còn nhân sự tổng hợp để sấy tóc không, giải phóng hoàn toàn thợ chính!
        int newStylingStart = i + requestCtx.NewServiceSegment.ServiceBlocks + requestCtx.NewServiceSegment.WaitingBlocks;
        for (int st = 0; st < requestCtx.NewServiceSegment.StylingBlocks; st++)
        {
            int targetIdx = newStylingStart + st;

            // Nẹp khiên đoản mạch chống tràn mảng IndexOutOfBound (pha sấy tràn qua giờ đóng cửa)
            if (targetIdx >= TotalBlocksInDay) return ValidationReason.AfterClosingTime;

            // Tiệm có đúng 3 người đi làm, hễ từ khách thứ 3 trở lên đang sấy là chặn, đợi ca sau
            if (timeline.StaffTimeLine[targetIdx] >= SalonConfigConstants.TotalStaffOnShift)
                return ValidationReason.StaffPoolFull;
        }

        // ==========================================
        // LUẬT 7 & 8: CHỐNG PHÂN MẢNH LỊCH — CHỈ ÁP CHO KHÁCH ONLINE.
        // Admin (Anh Chủ / Lễ tân) được thả lỏng: toàn quyền lấp gap / chấp nhận hở 30'.
        // ==========================================
        if (isSelfBooking)
        {
            // Nhánh 1: Quét sang trái (Before) - Chỉ chặn nếu chạm vào một ca bận khác
            int blocksBefore = 0;
            int checkIdx = i - 1;
            while (checkIdx >= 0 && timeline.StaffTimeLine[checkIdx] == 0)
            {
                blocksBefore++;
                checkIdx--;
            }
            // CẢI TIẾN: checkIdx >= 0 nghĩa là phía trước khoảng trống có một ca bận chặn đầu
            if (blocksBefore == SalonConfigConstants.DeadGapBlocks && checkIdx >= 0) return ValidationReason.CreatesDeadGap;

            // Nhánh 2: Quét sang phải (After) - Chỉ chặn nếu bị một ca bận phía sau chặn đuôi
            int blocksAfter = 0;
            int checkAfterIdx = i + requestCtx.NewServiceSegment.TotalBlocks;
            while (checkAfterIdx < TotalBlocksInDay && timeline.StaffTimeLine[checkAfterIdx] == 0)
            {
                blocksAfter++;
                checkAfterIdx++;
            }
            // CẢI TIẾN: checkAfterIdx < TotalBlocksInDay nghĩa là phía sau khoảng trống có ca bận chặn đuôi
            if (blocksAfter == SalonConfigConstants.DeadGapBlocks && checkAfterIdx < TotalBlocksInDay) return ValidationReason.CreatesDeadGap;

            // LUẬT 8: Luật phòng thủ ca lớn từ xa (Nếu đặt lịch trước > 3 ngày, ca nhỏ < 2 tiếng không được phép nhảy vào giữa khoảng trống mênh mông >= 4 tiếng)
            if (requestCtx.NewServiceSegment.TotalBlocks < SalonConfigConstants.SmallServiceMaxBlocks &&
                requestCtx.DaysUntilBooking > SalonConfigConstants.FarBookingDaysThreshold)
            {
                int totalContinuousGap = blocksBefore + requestCtx.NewServiceSegment.TotalBlocks + blocksAfter;
                if (totalContinuousGap >= SalonConfigConstants.HugeGapBlocks && blocksBefore > 0 && blocksAfter > 0)
                {
                    return ValidationReason.FarFutureBigGap;
                }
            }
        }

        // Vượt qua toàn bộ tầng gác cổng áp dụng cho bối cảnh -> Slot hợp lệ hoàn hảo!
        return ValidationReason.Valid;
    }
}