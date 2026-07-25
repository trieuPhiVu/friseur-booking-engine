using System.Security.Claims;
using FriseurBooking.Application.Common.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;

namespace FriseurBooking.LandingPage.Components.Auth;

/// <summary>
/// (Ticket 11B) ICurrentUser cho Blazor Server: đọc danh tính từ AuthenticationStateProvider của CIRCUIT,
/// KHÔNG dùng IHttpContextAccessor. Lý do: <c>SchedulerCoordinator</c> là Scoped theo circuit, sống lâu hơn
/// HTTP request khởi tạo -> tới lúc lễ tân bấm walk-in/đổi status thì HttpContext đã null, actor sẽ rỗng.
/// <see cref="AuthenticationStateProvider.GetAuthenticationStateAsync"/> trên Blazor Server đã HOÀN TẤT ngay
/// từ lúc dựng circuit (auth chốt ở handshake) nên .GetAwaiter().GetResult() KHÔNG deadlock — đọc đồng bộ
/// an toàn để giữ interface ICurrentUser gọn (bool/string thay vì async).
/// </summary>
public sealed class CircuitCurrentUser(AuthenticationStateProvider authStateProvider) : ICurrentUser
{
    private ClaimsPrincipal User =>
        authStateProvider.GetAuthenticationStateAsync().GetAwaiter().GetResult().User;

    public bool IsAuthenticated => User.Identity?.IsAuthenticated ?? false;

    public string? DisplayName => User.FindFirst(ClaimTypes.Name)?.Value ?? User.Identity?.Name;
}
