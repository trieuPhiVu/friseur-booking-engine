namespace FriseurBooking.Application.Common.Interfaces;

/// <summary>
/// (Ticket 11B) Danh tính người đang thao tác — nguồn "actor" cho ActivityLog thay literal "Empfang".
/// Interface thuần (chỉ bool/string) để Domain/App không dính ASP.NET; mỗi host cắm implementation riêng:
///  • Blazor Server: đọc từ AuthenticationStateProvider của CIRCUIT (KHÔNG dùng IHttpContextAccessor —
///    HttpContext là null sau lần render đầu, mà coordinator sống theo circuit sẽ đọc ra rỗng). Xem CircuitCurrentUser.
///  • WebApi: đọc từ IHttpContextAccessor.HttpContext.User (mỗi request có HttpContext thật). Xem HttpContextCurrentUser.
/// Đường lên RBAC (bảng app_users) chỉ đổi cách nạp claim, GIỮ NGUYÊN interface này.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Đã đăng nhập chưa (cookie hợp lệ).</summary>
    bool IsAuthenticated { get; }

    /// <summary>Tên hiển thị lấy từ claim Name (login chung hiện để "Empfang"); null nếu chưa đăng nhập / không có tên.</summary>
    string? DisplayName { get; }

    /// <summary>
    /// Tên ghi vào nhật ký hoạt động. Chưa đăng nhập / login chung không mang tên -> fallback "Empfang"
    /// (đúng hành vi v1: 1 tài khoản quầy; RBAC sau này trả tên thật của thợ vào claim Name).
    /// </summary>
    string ActorName =>
        IsAuthenticated && !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName! : "Empfang";
}
