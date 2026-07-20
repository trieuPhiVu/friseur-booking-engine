namespace FriseurBooking.Domain.ValueObjects;

public class AppointmentTimeSegment
{
    private const int OpenHour = 9;
    private const int CloseHour = 19;
    public int ServiceBlocks { get; init; }
    public int WaitingBlocks { get; init; }
    public int StylingBlocks { get; init; }
    public int TotalBlocks => this.ServiceBlocks + this.WaitingBlocks + this.StylingBlocks;
    
    // Chính sách làm tròn phút -> block 30':
    //  • Pha ACTIVE (Service, Styling+buffer): CEIL (làm tròn LÊN) -> KHÔNG BAO GIỜ giữ chỗ thiếu giờ thợ.
    //    Config nhập ở granularity 5' (25/35/40'...) nên phải quy về lưới 30'; thà dư còn hơn xếp đè lúc
    //    thợ đang cắt dở (vd svc 40' -> 2 block = 60', KHÔNG rơi về 30' như Round cũ).
    //  • Pha WAITING (ngấm thuốc, thợ RẢNH): giữ Round -> không phình oan thời gian rảnh, vẫn cho ca khác gối đầu.

    // FACTORY 1: Phục vụ KHÁCH MỚI (Đổi từ số phút trong bảng Services)
    public static AppointmentTimeSegment CreateFromMinutes(int svc, int wait, int sty, int buf)
    {
        return new AppointmentTimeSegment
        {
            ServiceBlocks = (int)Math.Ceiling((double)svc / 30),
            WaitingBlocks = (int)Math.Round((double)wait / 30, MidpointRounding.AwayFromZero),
            StylingBlocks = (int)Math.Ceiling((double)(sty + buf) / 30)
        };
    }

    // FACTORY 2: Phục vụ LỊCH CŨ (Đổi từ 4 mốc DateTime của AppointmentTimeData)
    public static AppointmentTimeSegment CreateFromDateTimeBounds(DateTime start, DateTime svcEnd, DateTime waitEnd, DateTime end)
    {
        return new AppointmentTimeSegment
        {
            // Tính số block bằng cách lấy hiệu số khoảng thời gian chia cho 30 phút (đồng bộ chính sách với Factory 1)
            ServiceBlocks = (int)Math.Ceiling((svcEnd - start).TotalMinutes / 30),
            WaitingBlocks = (int)Math.Round((waitEnd - svcEnd).TotalMinutes / 30, MidpointRounding.AwayFromZero),
            StylingBlocks = (int)Math.Ceiling((end - waitEnd).TotalMinutes / 30)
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