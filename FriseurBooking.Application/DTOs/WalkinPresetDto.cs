namespace FriseurBooking.Application.DTOs;

/// <summary>
/// (Ticket 10B) Preset dịch vụ 1-chạm cho Quick Walk-in Popover — KHÁC <see cref="PublicServiceDto"/>:
/// phơi RIÊNG từng pha (Service/Warten/Styling/Buffer) để lễ tân ±15' vào pha Service (Q3) và để
/// <c>WalkinSlotAnalyzer</c> soi overlap/lồng pha Ủ real-time. Chỉ dùng nội bộ màn điều phối (admin),
/// KHÔNG lộ cho khách online.
/// </summary>
public record WalkinPresetDto(
    Guid Id,
    string Name,
    int ServiceMinutes,
    int WaitingMinutes,
    int StylingMinutes,
    int BufferMinutes,
    bool IsChemical,
    bool IsCutting,
    string? DisplayPrice)
{
    /// <summary>Tổng thời lượng khách ngồi tại tiệm (đồng công thức <c>PublicCatalogService</c>).</summary>
    public int TotalMinutes => ServiceMinutes + WaitingMinutes + StylingMinutes + BufferMinutes;
}
