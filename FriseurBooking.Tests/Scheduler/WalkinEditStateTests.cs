using FluentAssertions;
using FriseurBooking.Application.DTOs;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Ticket 10D — WalkinEditState: luồng chọn Chip / cộng-bớt phút (±15) trên draft walk-in.
/// Chốt Q3: ±15 vào pha Service (sàn 15'); [+15] luôn cho tăng; đổi chip reset delta;
/// EffectiveTotal (Analyzer + hiển thị) vs EffectiveService (backend override) đi cùng delta.
/// </summary>
public class WalkinEditStateTests
{
    // Chip đơn pha (Cắt/Gội Sấy): service = toàn bộ thời lượng, không Ủ/Styling.
    private static WalkinPresetDto Single(int service)
        => new(Guid.NewGuid(), "Herrenschnitt", service, 0, 0, 0, false, true, "25€");

    // Chip đa pha (Uốn/Nhuộm): Service -> Ủ -> Styling (+ buffer).
    private static WalkinPresetDto Multi(int service, int wait, int style, int buffer = 0)
        => new(Guid.NewGuid(), "Dauerwelle", service, wait, style, buffer, true, false, "60€");

    // ---------- (1) Trạng thái đầu: chưa chọn -> chưa cho Save, bộ ±15 khoá ----------
    [Fact]
    public void ChuaChon_KhongCoThoiLuong_KhoaSaveVaGiam()
    {
        var edit = new WalkinEditState();

        edit.HasSelection.Should().BeFalse();
        edit.Selected.Should().BeNull();
        edit.EffectiveTotalMinutes.Should().Be(0);
        edit.EffectiveServiceMinutes.Should().Be(0);
        edit.CanDecrease.Should().BeFalse();
    }

    // ---------- (2) Chọn chip đơn pha -> total == service == thời lượng preset ----------
    [Fact]
    public void ChonChipDonPha_TotalBangService()
    {
        var edit = new WalkinEditState();

        edit.SelectPreset(Single(30));

        edit.HasSelection.Should().BeTrue();
        edit.EffectiveTotalMinutes.Should().Be(30);
        edit.EffectiveServiceMinutes.Should().Be(30);
    }

    // ---------- (3) Chọn chip đa pha -> total gồm cả Ủ/Styling/Buffer, service chỉ phần active đầu ----------
    [Fact]
    public void ChonChipDaPha_TotalGomCacPha_ServiceRieng()
    {
        var edit = new WalkinEditState();

        edit.SelectPreset(Multi(service: 45, wait: 30, style: 15));   // total = 90

        edit.EffectiveTotalMinutes.Should().Be(90);
        edit.EffectiveServiceMinutes.Should().Be(45);
    }

    // ---------- (4) [+15] cộng vào CẢ total lẫn service ----------
    [Fact]
    public void Tang15_CongVaoTotalVaService()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Multi(service: 45, wait: 30, style: 15));   // total 90 / service 45

        edit.Increase();

        edit.EffectiveTotalMinutes.Should().Be(105);
        edit.EffectiveServiceMinutes.Should().Be(60);
    }

    // ---------- (5) [−15] bớt được khi pha Service còn trên sàn ----------
    [Fact]
    public void Giam15_BotDuocKhiConTrenSan()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Single(30));   // service 30 -> bớt 15 còn 15 (đúng sàn)

        edit.CanDecrease.Should().BeTrue();
        edit.Decrease();

        edit.EffectiveServiceMinutes.Should().Be(15);
        edit.EffectiveTotalMinutes.Should().Be(15);
    }

    // ---------- (6) [−15] SÀN 15': service ở đáy -> không cho bớt thêm ----------
    [Fact]
    public void Giam15_ChanTaiSan15()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Single(30));

        edit.Decrease();               // 30 -> 15
        edit.CanDecrease.Should().BeFalse();
        edit.Decrease();               // no-op (đã ở sàn)

        edit.EffectiveServiceMinutes.Should().Be(15);   // không tụt về 0 / âm
    }

    // ---------- (7) Đa pha: bớt chạm sàn pha Service, TỔNG vẫn còn Ủ + Styling ----------
    [Fact]
    public void DaPha_GiamChamSanService_TongVanConCacPhaSau()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Multi(service: 45, wait: 30, style: 15));   // service 45 / total 90

        edit.Decrease();   // service 30
        edit.Decrease();   // service 15 (sàn)

        edit.CanDecrease.Should().BeFalse();
        edit.EffectiveServiceMinutes.Should().Be(15);
        edit.EffectiveTotalMinutes.Should().Be(60);   // 15 + 30 (Ủ) + 15 (Styling)
    }

    // ---------- (8) [+15] KHÔNG bị chặn trần (banner lo cảnh báo lố — Q1 vẫn cho ghi) ----------
    [Fact]
    public void Tang15_KhongBiChanTran()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Single(30));

        edit.Increase();
        edit.Increase();
        edit.Increase();

        edit.EffectiveServiceMinutes.Should().Be(75);   // 30 + 3×15, không có trần
    }

    // ---------- (9) Đổi chip -> RESET delta về 0 ----------
    [Fact]
    public void DoiChip_ResetDelta()
    {
        var edit = new WalkinEditState();
        edit.SelectPreset(Single(30));
        edit.Increase();
        edit.Increase();                       // service 60

        edit.SelectPreset(Multi(service: 45, wait: 30, style: 15));   // chip mới

        edit.EffectiveServiceMinutes.Should().Be(45);   // trở lại thời lượng gốc chip mới
        edit.EffectiveTotalMinutes.Should().Be(90);
    }

    // ---------- (10) Chưa chọn -> [+15]/[−15] không làm gì ----------
    [Fact]
    public void ChuaChon_TangGiamKhongDoi()
    {
        var edit = new WalkinEditState();

        edit.Increase();
        edit.Decrease();

        edit.EffectiveTotalMinutes.Should().Be(0);
        edit.HasSelection.Should().BeFalse();
    }
}