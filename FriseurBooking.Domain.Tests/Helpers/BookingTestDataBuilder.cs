using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Tests.Helpers;

/// <summary>
/// Bộ dựng dữ liệu test cho Engine PER-STAFF: mỗi thợ 1 timeline bận riêng + cờ năng lực.
/// </summary>
public static class BookingTestDataBuilder
{
    private const int TotalBlocksInDay = 20;

    // Thợ mẫu cố định (id phân biệt vai trò)
    public static readonly Guid CutterId = Guid.Parse("11111111-1111-1111-1111-111111111111");   // iscutting
    public static readonly Guid ChemistId = Guid.Parse("22222222-2222-2222-2222-222222222222");  // ischemical
    public static readonly Guid GenericId = Guid.Parse("33333333-3333-3333-3333-333333333333");  // generic
    public static readonly Guid Generic2Id = Guid.Parse("44444444-4444-4444-4444-444444444444"); // generic #2

    public static StaffCapability Cap(Guid id, bool cutting = false, bool chemical = false) => new(id, cutting, chemical);

    public static IReadOnlyList<StaffCapability> Roster(params StaffCapability[] staff) => staff.ToList();

    /// <summary>Timeline per-staff RỖNG từ roster tùy biến.</summary>
    public static TimeLinesCtx EmptyTimelines(IReadOnlyList<StaffCapability> roster) =>
        new(roster
            .Select(s => new StaffTimeline(s.StaffId, s.IsCutting, s.IsChemical, new int[TotalBlocksInDay]))
            .ToList());

    /// <summary>
    /// Timeline mặc định cho các test KHÔNG quan tâm năng lực (L1/L2/L3): đúng 1 thợ ĐA-NĂNG (cắt + hóa chất),
    /// hoàn toàn rảnh -> luôn có ứng viên qua tầng per-staff, cô lập đúng luật đang test.
    /// </summary>
    public static TimeLinesCtx CreateEmptyTimelines() =>
        EmptyTimelines(Roster(Cap(GenericId, cutting: true, chemical: true)));

    /// <summary>
    /// Timeline 1 thợ duy nhất với mảng Busy đặt theo pattern "10010..." (cho L7/L8/occupancy).
    /// Thợ đa-năng để request generic/cắt/hóa chất đều coi là ứng viên.
    /// </summary>
    public static TimeLinesCtx SingleStaffPattern(string pattern)
    {
        var busy = new int[TotalBlocksInDay];
        for (int i = 0; i < pattern.Length && i < TotalBlocksInDay; i++) busy[i] = pattern[i] - '0';
        return new TimeLinesCtx(new List<StaffTimeline> { new(GenericId, IsCutting: true, IsChemical: true, Busy: busy) });
    }

    /// <summary>Đè 1 ca cũ lên timeline của 1 thợ cụ thể (mark Busy pha Service + Styling; pha Ủ RẢNH).</summary>
    public static void MockExistingAppointment(
        TimeLinesCtx ctx, Guid staffId, string startTimeStr, int svcMins, int waitMins, int styMins)
    {
        var line = ctx.Staff.First(s => s.StaffId == staffId);
        int startBlock = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.Parse(startTimeStr));
        var seg = AppointmentTimeSegment.CreateFromMinutes(svcMins, waitMins, styMins, 0);

        for (int b = 0; b < seg.ServiceBlocks; b++)
        {
            int idx = startBlock + b;
            if (idx < TotalBlocksInDay) line.Busy[idx]++;
        }
        int stylingStart = startBlock + seg.ServiceBlocks + seg.WaitingBlocks;
        for (int b = 0; b < seg.StylingBlocks; b++)
        {
            int idx = stylingStart + b;
            if (idx < TotalBlocksInDay) line.Busy[idx]++;
        }
    }

    /// <summary>Ca cũ (AppointmentTimeData) cho test BuildTimelines — quy từ "HH:mm" + số phút từng pha.</summary>
    public static AppointmentTimeData Appt(
        Guid staffId, string startTimeStr, int svcMins, int waitMins, int styMins,
        bool cutting = false, bool chemical = false)
    {
        var baseDate = DateTime.Today;
        var start = TimeOnly.Parse(startTimeStr);
        DateTime At(int addMins) => baseDate.Add(start.ToTimeSpan()).AddMinutes(addMins);
        return new AppointmentTimeData(
            StartTime: At(0),
            ServiceEnd: At(svcMins),
            WaitingEnd: At(svcMins + waitMins),
            EndTime: At(svcMins + waitMins + styMins),
            IsChemical: chemical,
            IsCutting: cutting,
            StaffId: staffId);
    }

    /// <summary>Mồi nhanh một Request Context từ số phút thực tế.</summary>
    public static BookingRequestCtx BuildRequestCtx(
        bool isCutting,
        bool isChemical,
        int maxParallelSlots = 1,
        int svcMins = 30,
        int waitMins = 0,
        int styMins = 30,
        int bufMins = 0,
        int cutoffBlockIdx = -1,
        int daysUntilBooking = 1,
        BookingContext context = BookingContext.SelfBooking,
        Guid? targetStaffId = null)
    {
        var config = new ServiceTimeConfig(
            ServiceMinutes: svcMins,
            WaitingMinutes: waitMins,
            StylingMinutes: styMins,
            BufferMinutes: bufMins,
            MaxParallelSlots: maxParallelSlots,
            IsChemical: isChemical,
            IsCutting: isCutting,
            DisplayPrice: "50€");

        var segment = AppointmentTimeSegment.CreateFromMinutes(svcMins, waitMins, styMins, bufMins);

        return new BookingRequestCtx(
            CutoffBlockIdx: cutoffBlockIdx,
            DaysUntilBooking: daysUntilBooking,
            ServiceTimeConfig: config,
            NewServiceSegment: segment,
            Context: context,
            TargetStaffId: targetStaffId);
    }
}
