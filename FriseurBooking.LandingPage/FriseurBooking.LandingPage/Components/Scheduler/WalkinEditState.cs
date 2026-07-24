using FriseurBooking.Application.DTOs;

namespace FriseurBooking.LandingPage.Components.Scheduler;

/// <summary>
/// Ticket 10D — trạng thái CHỈNH SỬA (in-memory) của Quick Walk-in Popover: preset đang chọn + tổng
/// delta phút do lễ tân bấm [−15]/[+15]. THUẦN, không I/O, không phụ thuộc Blazor — tách khỏi razor để
/// UNIT-TEST được luồng chọn chip / cộng-bớt phút mà KHÔNG cần bUnit.
///
/// Q3 (chốt thiết kế): ±15' cộng/bớt THẲNG vào pha Service (active). Với chip đơn pha (Cắt, Gội Sấy —
/// không có pha Ủ) đó là toàn bộ thời lượng. Sàn pha Service = 15' (không âm, không tụt về 0).
/// Nút [+15] LUÔN cho tăng (banner tự nhảy đỏ nếu lố — Q1 vẫn cho ghi); [−15] chặn tại sàn.
/// </summary>
public sealed class WalkinEditState
{
    /// <summary>Bước cộng/bớt cố định (mịn hơn lưới block 30' để lễ tân tinh chỉnh).</summary>
    public const int StepMinutes = 15;

    /// <summary>Sàn pha Service — không cho bớt xuống dưới mức này.</summary>
    public const int MinServiceMinutes = 15;

    private int _delta;   // bội số của 15, có thể âm; reset về 0 mỗi lần đổi preset

    /// <summary>Preset đang chọn (null = chưa chọn -> chưa cho Save, bộ ±15 khoá).</summary>
    public WalkinPresetDto? Selected { get; private set; }

    /// <summary>Đã chọn preset nào chưa (gate nút Save + kích hoạt bộ ±15).</summary>
    public bool HasSelection => Selected is not null;

    /// <summary>Pha Service hiệu dụng SAU ±15 (10E override khi CreateFromMinutes). 0 khi chưa chọn.</summary>
    public int EffectiveServiceMinutes => Selected is null ? 0 : Selected.ServiceMinutes + _delta;

    /// <summary>Tổng thời lượng hiệu dụng (Service±delta + Ủ + Styling + Buffer) — số HIỂN THỊ + đưa vào Analyzer.</summary>
    public int EffectiveTotalMinutes => Selected is null ? 0 : Selected.TotalMinutes + _delta;

    /// <summary>Chọn/đổi preset -> reset delta về 0 (mỗi chip khởi động lại từ thời lượng gốc).</summary>
    public void SelectPreset(WalkinPresetDto preset)
    {
        Selected = preset;
        _delta = 0;
    }

    /// <summary>Còn bớt được 15' mà pha Service không tụt dưới sàn không? (gate nút [−15]).</summary>
    public bool CanDecrease => HasSelection && EffectiveServiceMinutes - StepMinutes >= MinServiceMinutes;

    /// <summary>[+15m]: luôn cho tăng khi đã chọn preset (lố -> banner đỏ tự lo, Q1 vẫn ghi).</summary>
    public void Increase()
    {
        if (HasSelection) _delta += StepMinutes;
    }

    /// <summary>[−15m]: chỉ bớt khi pha Service còn trên sàn 15'.</summary>
    public void Decrease()
    {
        if (CanDecrease) _delta -= StepMinutes;
    }
}
