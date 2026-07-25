using System.Security.Claims;
using FriseurBooking.Application.Common.Interfaces;

namespace FriseurBooking.WebApi;

/// <summary>
/// (Ticket 11B) ICurrentUser cho WebApi: mỗi request có HttpContext THẬT -> đọc User qua IHttpContextAccessor.
/// (Blazor Server dùng bản CircuitCurrentUser vì HttpContext là null sau lần render đầu.)
/// </summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

    public string? DisplayName => User?.FindFirst(ClaimTypes.Name)?.Value ?? User?.Identity?.Name;
}
