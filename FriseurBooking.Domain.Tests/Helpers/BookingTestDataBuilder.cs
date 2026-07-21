using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Tests.Helpers;

public static class BookingTestDataBuilder
{
    private const int TotalBlocksInDay = 20;

    /// <summary>
    /// Khởi tạo một Timeline sạch sẽ, trống trơn (Toàn số 0) để sẵn sàng mock dữ liệu.
    /// </summary>
    public static TimeLinesCtx CreateEmptyTimelines()
    {
        return new TimeLinesCtx(
            StaffTimeLine: new int[TotalBlocksInDay],
            ChemicalTimeLine: new int[TotalBlocksInDay],
            CuttingTimeLine: new int[TotalBlocksInDay]
        );
    }
    /// <summary>
    /// Hàm đổi chuỗi ký tự thành mảng Timeline 20 phần tử phục vụ cho việc test nhanh.
    /// Ví dụ: "10001" -> [1, 0, 0, 0, 1, 0, 0, 0...]
    /// </summary>
    public static int[] CreateTimelineFromPattern(string pattern)
    {
        var timeline = new int[TotalBlocksInDay];
        if (string.IsNullOrEmpty(pattern)) return timeline;

        for (int i = 0; i < pattern.Length && i < TotalBlocksInDay; i++)
        {
            timeline[i] = pattern[i] - '0'; // Chuyển ký tự char '0'-'9' thành số int tương ứng
        }
        return timeline;
    }
    
    /// <summary>
    /// Mồi nhanh một Request Context từ số phút thực tế (Giống hệt DB đọc ra)
    /// </summary>
    public static BookingRequestCtx BuildRequestCtx(
        bool isCutting,
        bool isChemical,
        int maxParallelSlots = 1,
        int svcMins = 30,
        int waitMins = 0,
        int styMins = 30,
        int bufMins = 0,
        int cutoffBlockIdx = -1, // Cho phép cấu hình để test Luật 1
        int daysUntilBooking = 1, // Cho phép cấu hình để test Luật 8
        BookingContext context = BookingContext.SelfBooking) // Mặc định khách online (đủ 8 luật)
    {
        var config = new ServiceTimeConfig(
            ServiceMinutes: svcMins,
            WaitingMinutes: waitMins,
            StylingMinutes: styMins,
            BufferMinutes: bufMins,
            MaxParallelSlots: maxParallelSlots,
            IsChemical: isChemical,
            IsCutting: isCutting,
            DisplayPrice: "50€"
        );

        var segment = AppointmentTimeSegment.CreateFromMinutes(svcMins, waitMins, styMins, bufMins);

        return new BookingRequestCtx(
            CutoffBlockIdx: cutoffBlockIdx,
            DaysUntilBooking: daysUntilBooking,
            ServiceTimeConfig: config,
            NewServiceSegment: segment,
            Context: context
        );
    }
    
    /// <summary>
    /// Mồi nhanh một ca lịch hẹn cũ (Appointment) đè lên mảng RAM bằng cách gõ chuỗi "HH:mm"
    /// </summary>
    public static void MockExistingAppointment(
        TimeLinesCtx timelines,
        string startTimeStr,
        int svcMins,
        int waitMins,
        int styMins,
        bool isCutting,
        bool isChemical)
    {
        // 1. Quy đổi chuỗi "10:30" thành Block Index khởi đầu
        var startTime = TimeOnly.Parse(startTimeStr);
        int startBlock = AppointmentTimeSegment.ConvertTimeToBlockIndex(startTime);

        // 2. Tính số lượng block của từng pha từ số phút
        var segment = AppointmentTimeSegment.CreateFromMinutes(svcMins, waitMins, styMins, 0);

        // 3. Đổ tải vào mảng RAM y hệt logic của hàm BuildTimelines ngoài đời
        for (int b = 0; b < segment.ServiceBlocks; b++)
        {
            int idx = startBlock + b;
            if (idx < 20)
            {
                timelines.StaffTimeLine[idx]++;
                if (isChemical) timelines.ChemicalTimeLine[idx]++;
                if (isCutting) timelines.CuttingTimeLine[idx]++;
            }
        }

        int stylingStart = startBlock + segment.ServiceBlocks + segment.WaitingBlocks;
        for (int b = 0; b < segment.StylingBlocks; b++)
        {
            int idx = stylingStart + b;
            if (idx < 20)
            {
                timelines.StaffTimeLine[idx]++;
            }
        }
    }
}