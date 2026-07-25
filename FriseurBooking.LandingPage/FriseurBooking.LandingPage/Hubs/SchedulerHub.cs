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

    // Tên message đẩy về client. Payload 2 phần:
    //   [0] ngày (yyyy-MM-dd) vừa có ca thay đổi
    //   [1] originId — dấu vân tay của MÀN đã gây ra thay đổi (xem OriginId của SchedulerCoordinator).
    //       Máy nhận so với origin của chính mình: khác nhau = việc do MÁY KHÁC làm -> kêu chuông.
    //       Chuỗi rỗng = nguồn ngoài (khách đặt online / job nền) -> luôn coi là "máy khác".
    public const string AppointmentsChanged = "AppointmentsChanged";

    // originId dùng cho tín hiệu KHÔNG phát ra từ một màn Live-Dispatch nào (đặt online, job nền).
    public const string ExternalOrigin = "";
}