using Microsoft.AspNetCore.SignalR;

namespace FriseurBooking.LandingPage.Hubs;

/// <summary>
/// Kênh SignalR "live push" của Live Scheduler. Hub để trống (không giữ trạng thái):
/// server chỉ broadcast qua IHubContext khi có ca đổi, còn trang Timeline là client lắng nghe.
/// </summary>
public class SchedulerHub : Hub
{
    // Đường map hub trong pipeline
    public const string Route = "/hubs/scheduler";

    // Tên message đẩy về client kèm payload là ngày (yyyy-MM-dd) vừa có ca thay đổi
    public const string AppointmentsChanged = "AppointmentsChanged";
}