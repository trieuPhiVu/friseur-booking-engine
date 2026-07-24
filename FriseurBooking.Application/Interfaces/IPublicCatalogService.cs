using FriseurBooking.Application.DTOs;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IPublicCatalogService
{
    Task<Result<IReadOnlyList<PublicServiceDto>>> GetAvailableServicesAsync();

    /// <summary>
    /// (Ticket 10B) Top-N dịch vụ làm PRESET walk-in 1-chạm, theo đúng thứ tự <c>sortorder</c> của repo
    /// (anh chủ chỉnh thứ tự chip = chỉnh <c>sortorder</c>, zero query mới). Phơi từng pha để popover ±15'.
    /// </summary>
    Task<Result<IReadOnlyList<WalkinPresetDto>>> GetWalkinPresetsAsync(int take = 8);
}