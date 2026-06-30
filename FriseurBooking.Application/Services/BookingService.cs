using FriseurBooking.Application.Features.Booking.Models;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Services;

public class BookingService(IHairServiceRepository hairServiceRepository, IDateTimeProvider dateTimeProvider) : IBookingService
{
    private const int TotalBlocksInDay = 20;

    public async Task<Result<AvailableSlotsResponse>> GetAvailableSlotsAsync(GetAvailableSlotsRequest request)
    {
        // ==========================================
        // 1. KHỞI TẠO VÀ CẤU HÌNH DỮ LIỆU KHÁCH HÀNG MỚI
        // ==========================================
        
        // Lấy cấu hình thời gian (phút) của dịch vụ được yêu cầu
        var serviceTimeConfigResult = await hairServiceRepository.GetServiceTimeConfigAsync(request.ServiceId);
        if (serviceTimeConfigResult.IsFailure)
        {
            return Result<AvailableSlotsResponse>.Failure(serviceTimeConfigResult.ErrorInfo);
        }

        var serviceTimeConfig = serviceTimeConfigResult.Value;

        // Quy đổi tổng số phút cấu hình thô thành các khối block (mỗi block tương ứng 30 phút)
        var newServiceSegment = AppointmentTimeSegment.CreateFromMinutes(
            serviceTimeConfig.ServiceMinutes,
            serviceTimeConfig.WaitingMinutes,
            serviceTimeConfig.StylingMinutes,
            serviceTimeConfig.BufferMinutes);

        // ==========================================
        // 2. TÍNH TOÁN VÀ PHÂN BỔ TẢI CỦA CÁC LỊCH HẸN HIỆN TẠI (LỊCH CŨ)
        // ==========================================

        var existingAppointmentsResult = await hairServiceRepository.GetExistingAppointmentsAsync(request.Date);
        if (existingAppointmentsResult.IsFailure)
        {
            return Result<AvailableSlotsResponse>.Failure(existingAppointmentsResult.ErrorInfo);
        }

        // staffTimeLine: Quản lý tổng số khách hàng song song trong tiệm
        int[] staffTimeLine = new int[TotalBlocksInDay];
        // chemicalTimeLine: Quản lý riêng số lượng ca hóa chất đang trong giai đoạn xử lý ban đầu (Pha đầu)
        int[] chemicalTimeLine = new int[TotalBlocksInDay];

        // Duyệt qua từng lịch hẹn cũ để lập bản đồ phân bổ mật độ công việc trong ngày
        foreach (var appointment in existingAppointmentsResult.Value)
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

        // ==========================================
        // 3. THỰC THI THUẬT TOÁN QUÉT VÀ TÌM KIẾM KHUNG GIỜ TRỐNG PHÙ HỢP
        // ==========================================

        var resultSlots = new List<string>();
        int totalBlocksNeeded = newServiceSegment.TotalBlocks;

        // Bốc giờ thời gian thực tại Đức ra để đối chiếu
        DateTime berlinNow = dateTimeProvider.GetBerlinNow();
        DateOnly berlinToday = DateOnly.FromDateTime(berlinNow);
        
        int cutoffBlockIdx = -1;

        // Kiểm tra nếu khách đặt lịch cho chính ngày hôm nay
        if (request.Date == berlinToday)
        {
            TimeOnly timeNow = TimeOnly.FromDateTime(berlinNow);
            TimeOnly earliestAllowableTime = timeNow.AddMinutes(45); // 45p Lead Time
            cutoffBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(earliestAllowableTime);
        }
        // Tính toán khoảng cách ngày nhằm phục vụ quy tắc giữ chỗ phòng thủ cho các ca lớn từ xa
        int daysUntilBooking = request.Date.DayNumber - berlinToday.DayNumber;

        // Mô phỏng thử nghiệm đặt lịch tại từng chỉ mục thời gian (i) trong ngày
        for (int i = 0; i < TotalBlocksInDay; i++)
        {
            // Nếu ô đang xét nằm trong quá khứ thì bỏ qua
            if (i <= cutoffBlockIdx)
            {
                continue;
            }
            
            // QUY TẮC GIỜ ĐÓNG CỬA: Nếu thời gian hoàn thành vượt quá thời gian hoạt động của tiệm thì dừng quét
            if (i + totalBlocksNeeded > TotalBlocksInDay)
                break;

            bool isSlotValid = true;

            // Tính toán vị trí block muộn nhất có thể bắt đầu trong ngày
            int latestValidBlockIdx = TotalBlocksInDay - totalBlocksNeeded;
            
            // QUY TẮC KHUNG GIỜ VÀNG: Ca siêu lớn (>= 3,5 tiếng) bắt buộc phải dồn về đầu buổi sáng (ô 0) hoặc đầu buổi chiều (ô 9)
            if (totalBlocksNeeded >= 7 && i != 0 && i != 9 && i != latestValidBlockIdx)
            {
                continue;
            }
            
            // QUY TẮC CHẶN TRÙNG HÓA CHẤT: Đảm bảo không có 2 ca hóa chất xử lý pha đầu song song cùng lúc
            if (serviceTimeConfig.IsChemical)
            {
                for (int s = 0; s < newServiceSegment.ServiceBlocks; s++)
                {
                    if (i + s >= TotalBlocksInDay || chemicalTimeLine[i + s] >= 1)
                    {
                        isSlotValid = false;
                        break;
                    }
                }
            }

            if (!isSlotValid) continue;

            // KIỂM TRA TẢI PHA ĐẦU: Đảm bảo tổng số khách không vượt quá giới hạn song song cho phép
            for (int s = 0; s < newServiceSegment.ServiceBlocks; s++)
            {
                if (staffTimeLine[i + s] >= serviceTimeConfig.MaxParallelSlots)
                {
                    isSlotValid = false;
                    break;
                }
            }

            if (!isSlotValid) continue;

            // KIỂM TRA TẢI PHA CUỐI: Xác thực khả năng quay lại hỗ trợ hoàn thiện của kỹ thuật viên chính
            int newStylingStart = i + newServiceSegment.ServiceBlocks + newServiceSegment.WaitingBlocks;
            for (int st = 0; st < newServiceSegment.StylingBlocks; st++)
            {
                int targetIdx = newStylingStart + st;
                if (targetIdx >= TotalBlocksInDay || staffTimeLine[targetIdx] >= serviceTimeConfig.MaxParallelSlots)
                {
                    isSlotValid = false;
                    break;
                }
            }

            if (!isSlotValid) continue;

            // QUY TẮC PHÒNG CHỐNG PHÂN MẢNH LỊCH (FRAGMENTATION)
            int blocksBefore = 0;
            int checkIdx = i - 1;

            // Tính toán khoảng trống khả dụng liên tục phía trước vị trí hiện tại
            while (checkIdx >= 0 && staffTimeLine[checkIdx] < serviceTimeConfig.MaxParallelSlots)
            {
                blocksBefore++;
                checkIdx--;
            }

            // Loại bỏ slot nếu để lại khoảng trống cô lập duy nhất 1 block (30 phút) không thể bán cho ai khác
            if (blocksBefore == 1) isSlotValid = false;

            if (isSlotValid)
            {
                int blocksAfter = 0;
                int checkAfterIdx = i + totalBlocksNeeded;

                // Tính toán khoảng trống khả dụng liên tục phía sau vị trí hiện tại
                while (checkAfterIdx < TotalBlocksInDay &&
                       staffTimeLine[checkAfterIdx] < serviceTimeConfig.MaxParallelSlots)
                {
                    blocksAfter++;
                    checkAfterIdx++;
                }

                // Loại bỏ slot nếu để lại khoảng trống cô lập duy nhất 1 block phía sau
                if (blocksAfter == 1) isSlotValid = false;

                // LUẬT PHÒNG THỦ CA LỚN: Ép các ca nhỏ (< 2 tiếng) đặt lịch từ xa (> 3 ngày) phải dồn về rìa các khoảng trống
                if (isSlotValid && totalBlocksNeeded < 4 && daysUntilBooking > 3)
                {
                    int totalContinuousGap = blocksBefore + totalBlocksNeeded + blocksAfter;
                    if (totalContinuousGap >= 8 && blocksBefore > 0 && blocksAfter > 0)
                    {
                        isSlotValid = false;
                    }
                }
            }

            // HỢP LỆ: Chuyển đổi chỉ mục block thành định dạng chuỗi giờ hiển thị (Ví dụ: "09:30")
            if (isSlotValid)
            {
                resultSlots.Add(AppointmentTimeSegment.ConvertBlockIndexToTimeString(i));
            }
        }

        var response = new AvailableSlotsResponse { AvailableSlots = resultSlots };
        return Result<AvailableSlotsResponse>.Success(response);
    }
}