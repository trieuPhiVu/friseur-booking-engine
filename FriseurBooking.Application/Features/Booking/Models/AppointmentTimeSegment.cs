namespace FriseurBooking.Application.Features.Booking.Models;

public class AppointmentTimeSegment
{
    private const int OpenHour = 9;
    private const int CloseHour = 19;
    public int ServiceBlocks { get; init; }
    public int WaitingBlocks { get; init; }
    public int StylingBlocks { get; init; }
    public int TotalBlocks => this.ServiceBlocks + this.WaitingBlocks + this.StylingBlocks;
    
    // FACTORY 1: Phục vụ KHÁCH MỚI (Đổi từ số phút trong bảng Services)
    public static AppointmentTimeSegment CreateFromMinutes(int svc, int wait, int sty, int buf)
    {
        return new AppointmentTimeSegment
        {
            ServiceBlocks = (int)Math.Round((double)svc / 30, MidpointRounding.AwayFromZero),
            WaitingBlocks = (int)Math.Round((double)wait / 30, MidpointRounding.AwayFromZero),
            StylingBlocks = (int)Math.Round((double)(sty + buf) / 30, MidpointRounding.AwayFromZero)
        };
    }

    // FACTORY 2: Phục vụ LỊCH CŨ (Đổi từ 4 mốc DateTime của AppointmentTimeData)
    public static AppointmentTimeSegment CreateFromDateTimeBounds(DateTime start, DateTime svcEnd, DateTime waitEnd, DateTime end)
    {
        return new AppointmentTimeSegment
        {
            // Tính số block bằng cách lấy hiệu số khoảng thời gian chia cho 30 phút
            ServiceBlocks = (int)Math.Round((svcEnd - start).TotalMinutes / 30, MidpointRounding.AwayFromZero),
            WaitingBlocks = (int)Math.Round((waitEnd - svcEnd).TotalMinutes / 30, MidpointRounding.AwayFromZero),
            StylingBlocks = (int)Math.Round((end - waitEnd).TotalMinutes / 30, MidpointRounding.AwayFromZero)
        };
    }
    
    // --- HELPER METHODS QUY ĐỔI TRÊN RAM ---
    public static int ConvertTimeToBlockIndex(DateTime dateTime)
    {
        // Đảm bảo bốc chuẩn Giờ/Phút độc lập múi giờ (Ví dụ tiệm cấu hình chuẩn Đức)
        int hour = dateTime.Hour;
        int minute = dateTime.Minute;
        return ((hour - OpenHour) * 60 + minute) / 30;
    }
    public static int ConvertTimeToBlockIndex(TimeOnly timeOnly)
    {
        return ((timeOnly.Hour - OpenHour) * 60 + timeOnly.Minute) / 30;
    }
    public static string ConvertBlockIndexToTimeString(int blockIndex)
    {
        int totalMinutes = blockIndex * 30;
        int hour = OpenHour + (totalMinutes / 60);
        int minute = totalMinutes % 60;
        return $"{hour:D2}:{minute:D2}";
    }
}