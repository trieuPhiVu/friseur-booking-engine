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
    public static (int[] StaffTimeLine, int[] ChemicalTimeLine) BuildTimelines(
        IReadOnlyList<AppointmentTimeData> existingAppointments)
    {
        int[] staffTimeLine = new int[TotalBlocksInDay];
        int[] chemicalTimeLine = new int[TotalBlocksInDay];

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
        return (staffTimeLine, chemicalTimeLine);
    }
    
    
    /// <summary>
    /// Xác định một ô Index (i) cụ thể có đủ điều kiện để kích hoạt lịch hẹn mới hay không.
    /// </summary>
    public static bool IsSlotValid(int i, BookingRequestCtx req, TimeLinesCtx timeline)
    {
        // LUẬT 1: Phòng thủ thời gian quá khứ (Tránh việc đặt lịch gối đầu vào khung giờ đã trôi qua trong ngày)
        if (i <= req.CutoffBlockIdx) return false;
        
        // LUẬT 2: Quy tắc giờ đóng cửa (Tổng số block cần thiết của toàn ca không được vượt biên giới hạn ngày)
        if (i + req.NewServiceSegment.TotalBlocks > TotalBlocksInDay) return false;

        int latestValidBlockIdx = TotalBlocksInDay - req.NewServiceSegment.TotalBlocks;
        
        // LUẬT 3: Quy tắc khung giờ vàng (Ca siêu lớn >= 3.5 tiếng bắt buộc phải đặt vào đầu ca sáng, đầu ca chiều hoặc sát giờ đóng cửa để tránh nát lịch)
        if (req.NewServiceSegment.TotalBlocks >= 7 && i != 0 && i != 9 && i != latestValidBlockIdx) return false;
        
        // LUẬT 4: Quy tắc chặn trùng hóa chất song song (Một thợ tại một thời điểm đéo thể bôi thuốc hóa chất cho 2 đầu cùng lúc)
        if (req.ServiceTimeConfig.IsChemical)
        {
            for (int s = 0; s < req.NewServiceSegment.ServiceBlocks; s++)
            {
                if (timeline.ChemicalTimeLine[i + s] >= 1) return false;
            }
        }

        // LUẬT 5: Kiểm tra giới hạn tải pha đầu (Bảo đảm không vượt quá cấu hình số khách song song tối đa của thợ)
        for (int s = 0; s < req.NewServiceSegment.ServiceBlocks; s++)
        {
            if (timeline.StaffTimeLine[i + s] >= req.ServiceTimeConfig.MaxParallelSlots) return false;
        }

        // LUẬT 6: Kiểm tra giới hạn tải pha cuối (Nẹp khiên đoản mạch targetIdx >= TotalBlocksInDay để triệt tiêu lỗi tràn mảng IndexOutOfBound)
        int newStylingStart = i + req.NewServiceSegment.ServiceBlocks + req.NewServiceSegment.WaitingBlocks;
        for (int st = 0; st < req.NewServiceSegment.StylingBlocks; st++)
        {
            int targetIdx = newStylingStart + st;
            
            if (targetIdx >= TotalBlocksInDay || timeline.StaffTimeLine[targetIdx] >= req.ServiceTimeConfig.MaxParallelSlots) 
                return false;
        }

        // LUẬT 7: Quy tắc phòng chống phân mảnh lịch (Fragmentation) - Triệt tiêu các khoảng trống cô lập đúng 1 block (30 phút) chết
        // Khúc này bẻ về kiểm tra mảng tải == 0 (Ô trống hoàn toàn tuyệt đối)
        int blocksBefore = 0;
        int checkIdx = i - 1;
        while (checkIdx >= 0 && timeline.StaffTimeLine[checkIdx] == 0)
        {
            blocksBefore++;
            checkIdx--;
        }
        if (blocksBefore == 1) return false;

        int blocksAfter = 0;
        int checkAfterIdx = i + req.NewServiceSegment.TotalBlocks;
        while (checkAfterIdx < TotalBlocksInDay && timeline.StaffTimeLine[checkAfterIdx] == 0)
        {
            blocksAfter++;
            checkAfterIdx++;
        }
        if (blocksAfter == 1) return false;

        // LUẬT 8: Luật phòng thủ ca lớn từ xa (Nếu đặt lịch trước > 3 ngày, ca nhỏ < 2 tiếng không được phép nhảy vào giữa khoảng trống mênh mông >= 4 tiếng)
        if (req.NewServiceSegment.TotalBlocks < 4 && req.DaysUntilBooking > 3)
        {
            int totalContinuousGap = blocksBefore + req.NewServiceSegment.TotalBlocks + blocksAfter;
            if (totalContinuousGap >= 8 && blocksBefore > 0 && blocksAfter > 0)
            {
                return false;
            }
        }

        // Vượt qua toàn bộ 8 tầng gác cổng -> Slot hợp lệ hoàn hảo!
        return true;
    }
}