namespace FriseurBooking.Application.Features.Booking.Models;

public class AppointmentTimeSegment
{
    private int ServiceBlocks { get; init; }
    private int WaitingBlocks { get; init; }
    private int StylingBlocks { get; init; }
    public int TotalBlocks => this.ServiceBlocks + this.WaitingBlocks + this.StylingBlocks;
    
    public static AppointmentTimeSegment CreateFromMinutes(int svc, int wait, int sty, int buf)
    {
        // Ép tổng thời gian về các Block 30 phút chẵn
        return new AppointmentTimeSegment
        {
            ServiceBlocks = (int)Math.Round((double)svc / 30, MidpointRounding.AwayFromZero),
            WaitingBlocks = (int)Math.Round((double)wait / 30, MidpointRounding.AwayFromZero),
            // Gom Buffer chung vào Styling để khóa chân thợ ở chặng cuối
            StylingBlocks = (int)Math.Round((double)(sty + buf) / 30, MidpointRounding.AwayFromZero)
        };
    }
}