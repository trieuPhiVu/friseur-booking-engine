namespace FriseurBooking.Domain.Contexts;

// Gom nhóm 2 bản đồ tải trên RAM
public record TimeLinesCtx(
    int[] StaffTimeLine,
    int[] ChemicalTimeLine,
    int[] CuttingTimeLine
);