using FluentAssertions;
using FriseurBooking.Domain.Enums;
using FriseurBooking.LandingPage.Components.Scheduler;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// (Ticket 03D) Khóa bản đồ <see cref="ValidationReason"/> -> nhãn lý do bơm lên bóng ma ĐỎ:
///  • Mọi lý do CHẶN đều có nhãn tiếng Đức ngắn (không rỗng) -> lễ tân luôn thấy VÌ SAO.
///  • <see cref="ValidationReason.Valid"/> trả rỗng (bóng xanh không cần nhãn).
/// </summary>
public class SchedulerVisualsReasonLabelTests
{
    [Fact]
    public void ReasonLabel_Valid_ReturnsEmpty()
        => SchedulerVisuals.ReasonLabel(ValidationReason.Valid).Should().BeEmpty();

    [Theory]
    [InlineData(ValidationReason.PastCutoff)]
    [InlineData(ValidationReason.AfterClosingTime)]
    [InlineData(ValidationReason.CuttingLaneFull)]
    [InlineData(ValidationReason.ChemicalLaneFull)]
    [InlineData(ValidationReason.StaffPoolFull)]
    [InlineData(ValidationReason.CustomerDoubleBooked)]
    [InlineData(ValidationReason.StaffColumnBusy)]
    [InlineData(ValidationReason.GoldenHourViolation)]
    [InlineData(ValidationReason.CreatesDeadGap)]
    [InlineData(ValidationReason.FarFutureBigGap)]
    public void ReasonLabel_EveryBlockingReason_HasNonEmptyLabel(ValidationReason reason)
        => SchedulerVisuals.ReasonLabel(reason).Should().NotBeNullOrWhiteSpace();

    [Theory]
    [InlineData(ValidationReason.CustomerDoubleBooked, "Kunde doppelt gebucht")]
    [InlineData(ValidationReason.StaffPoolFull, "Kein Föhn-Platz frei")]
    [InlineData(ValidationReason.CuttingLaneFull, "Schneidestuhl belegt")]
    [InlineData(ValidationReason.ChemicalLaneFull, "Färben ausgelastet")]
    [InlineData(ValidationReason.AfterClosingTime, "Nach Öffnungszeit")]
    [InlineData(ValidationReason.PastCutoff, "Vergangenheit")]
    [InlineData(ValidationReason.StaffColumnBusy, "Platz belegt")]
    public void ReasonLabel_MapsToExpectedGermanChip(ValidationReason reason, string expected)
        => SchedulerVisuals.ReasonLabel(reason).Should().Be(expected);
}
