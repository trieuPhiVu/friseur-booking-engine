using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Services;

public static class BookingEngine
{
    private const int TotalBlocksInDay = 20;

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
    /// </summary>
    public static bool IsSlotValid(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
    {
        // LUẬT 1: Phòng thủ thời gian quá khứ (Tránh việc đặt lịch gối đầu vào khung giờ đã trôi qua trong ngày)
        if (i <= requestCtx.CutoffBlockIdx) return false;
        
        // LUẬT 2: Quy tắc giờ đóng cửa (Tổng số block cần thiết của toàn ca không được vượt biên giới hạn ngày)
        if (i + requestCtx.NewServiceSegment.TotalBlocks > TotalBlocksInDay) return false;

        int latestValidBlockIdx = TotalBlocksInDay - requestCtx.NewServiceSegment.TotalBlocks;
        
        // LUẬT 3: Quy tắc khung giờ vàng (Ca siêu lớn >= 3.5 tiếng bắt buộc phải đặt vào đầu ca sáng, đầu ca chiều hoặc sát giờ đóng cửa để tránh nát lịch)
        if (requestCtx.NewServiceSegment.TotalBlocks >= 7 && i != 0 && i != 9 && i != latestValidBlockIdx) return false;
        
        // ==========================================
        // ⚔️ TẦNG 2: KIỂM TRA GIỚI HẠN TẢI THEO TỪNG PHÂN LÔ TAY NGHỀ
        // ==========================================
        
        // LUẬT 4 & 5: Kiểm tra tải pha đầu (Thực hiện kỹ thuật / Vào thuốc / Cắt tóc)
        for (int s = 0; s < requestCtx.NewServiceSegment.ServiceBlocks; s++)
        {
            int targetIdx = i + s;
            
            // B. Nếu là dịch vụ hóa chất, check xem có vượt quá giới hạn bôi thuốc song song không
            if (requestCtx.ServiceTimeConfig.IsChemical && 
                timeline.ChemicalTimeLine[targetIdx] >= requestCtx.ServiceTimeConfig.MaxParallelSlots) return false;

            // C. Cắt thì muôn đời Anh Chủ chỉ gánh được 1 đầu! Không xài MaxParallelSlots ở đây.
            if (requestCtx.ServiceTimeConfig.IsCutting && 
                timeline.CuttingTimeLine[targetIdx] >= 1) return false;
        }
        
        // LUẬT 6: Kiểm tra giới hạn tải pha cuối (Sấy tạo kiểu / Hoàn thiện)
        // Khúc này 3 người bọc lót tốt -> Chỉ check xem còn nhân sự tổng hợp để sấy tóc không, giải phóng hoàn toàn thợ chính!
        int newStylingStart = i + requestCtx.NewServiceSegment.ServiceBlocks + requestCtx.NewServiceSegment.WaitingBlocks;
        for (int st = 0; st < requestCtx.NewServiceSegment.StylingBlocks; st++)
        {
            int targetIdx = newStylingStart + st;
            
            // Nẹp khiên đoản mạch chống tràn mảng IndexOutOfBound
            if (targetIdx >= TotalBlocksInDay) return false;
        
            // Tiệm có đúng 3 người đi làm, hễ từ khách thứ 3 trở lên đang sấy là chặn, đợi ca sau
            if (timeline.StaffTimeLine[targetIdx] >= SalonConfigConstants.TotalStaffOnShift) return false;
        }

        // ==========================================
        // LUẬT 7: QUY TẮC PHÒNG CHỐNG PHÂN MẢNH LỊCH (SỬA ĐỔI CHUẨN CHỈNH)
        // ==========================================
    
        // Nhánh 1: Quét sang trái (Before) - Chỉ chặn nếu chạm vào một ca bận khác
        int blocksBefore = 0;
        int checkIdx = i - 1;
        while (checkIdx >= 0 && timeline.StaffTimeLine[checkIdx] == 0)
        {
            blocksBefore++;
            checkIdx--;
        }
        // CẢI TIẾN: checkIdx >= 0 nghĩa là phía trước khoảng trống có một ca bận chặn đầu
        if (blocksBefore == 1 && checkIdx >= 0) return false;

        // Nhánh 2: Quét sang phải (After) - Chỉ chặn nếu bị một ca bận phía sau chặn đuôi
        int blocksAfter = 0;
        int checkAfterIdx = i + requestCtx.NewServiceSegment.TotalBlocks;
        while (checkAfterIdx < TotalBlocksInDay && timeline.StaffTimeLine[checkAfterIdx] == 0)
        {
            blocksAfter++;
            checkAfterIdx++;
        }
        // CẢI TIẾN: checkAfterIdx < TotalBlocksInDay nghĩa là phía sau khoảng trống có ca bận chặn đuôi
        if (blocksAfter == 1 && checkAfterIdx < TotalBlocksInDay) return false;

        // LUẬT 8: Luật phòng thủ ca lớn từ xa (Nếu đặt lịch trước > 3 ngày, ca nhỏ < 2 tiếng không được phép nhảy vào giữa khoảng trống mênh mông >= 4 tiếng)
        if (requestCtx.NewServiceSegment.TotalBlocks < 4 && requestCtx.DaysUntilBooking > 3)
        {
            int totalContinuousGap = blocksBefore + requestCtx.NewServiceSegment.TotalBlocks + blocksAfter;
            if (totalContinuousGap >= 8 && blocksBefore > 0 && blocksAfter > 0)
            {
                return false;
            }
        }

        // Vượt qua toàn bộ 8 tầng gác cổng -> Slot hợp lệ hoàn hảo!
        return true;
    }
}