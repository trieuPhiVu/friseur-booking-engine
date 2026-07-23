using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Domain.Services;

public static class BookingEngine
{
    // Alias nội bộ TRỎ THẲNG về nguồn chân lý duy nhất -> đổi quy mô lưới chỉ sửa 1 nơi (chống drift).
    private const int TotalBlocksInDay = SalonConfigConstants.TotalBlocksInDay;

    /// <summary>
    /// PHƯƠNG THỨC LÕI: Mô hình hóa lịch cũ thành bản đồ tải PER-STAFF trên RAM.
    /// Mỗi thợ THẬT (roster) có một timeline bận riêng: chỉ đánh dấu pha Service + Styling
    /// (pha Ủ để RẢNH -> ca khác lồng vào được). Ca đã gán thợ dồn vào đúng thân thợ đó;
    /// ca Warteliste (Guid.Empty) / thợ đã nghỉ vẫn CHIẾM 1 thân thợ hợp vai để chống overbook.
    /// </summary>
    /// <param name="existingAppointments">Lịch cũ của cả tiệm trong ngày (chỉ đọc, phòng Side-Effect)</param>
    /// <param name="roster">Danh sách thợ THẬT đang hoạt động kèm năng lực (do Application bơm vào)</param>
    public static TimeLinesCtx BuildTimelines(
        IReadOnlyList<AppointmentTimeData> existingAppointments,
        IReadOnlyList<StaffCapability> roster)
    {
        // 1. Seed mỗi thợ roster 1 timeline bận rỗng
        var staffLines = roster
            .Select(s => new StaffTimeline(s.StaffId, s.IsCutting, s.IsChemical, new int[TotalBlocksInDay]))
            .ToList();
        var byId = staffLines.ToDictionary(s => s.StaffId);

        foreach (var appointment in existingAppointments)
        {
            var segment = AppointmentTimeSegment.CreateFromDateTimeBounds(
                appointment.StartTime,
                appointment.ServiceEnd,
                appointment.WaitingEnd,
                appointment.EndTime);

            int startBlock = AppointmentTimeSegment.ConvertTimeToBlockIndex(appointment.StartTime);

            if (byId.TryGetValue(appointment.StaffId, out var line))
            {
                // Ca đã gán thợ thật -> dồn tải vào đúng thân thợ đó
                MarkBusy(line.Busy, startBlock, segment);
            }
            else
            {
                // Ca Warteliste (Guid.Empty) hoặc thợ đã nghỉ: vẫn chiếm 1 thân thợ hợp vai
                // (dồn lên ứng viên ít tải nhất còn rảnh; bí thì ép lên ít tải nhất — over-count phòng thủ).
                var host = PickHostForUnassigned(
                    staffLines, startBlock, segment, appointment.IsCutting, appointment.IsChemical);
                if (host is not null) MarkBusy(host.Busy, startBlock, segment);
            }
        }

        return new TimeLinesCtx(staffLines);
    }

    /// <summary>
    /// Xác định một ô Index (i) có đủ điều kiện kích hoạt lịch hẹn mới hay không.
    /// Wrapper mỏng cho <see cref="ValidateSlot"/> — giữ chữ ký bool cho call-site chỉ cần Đúng/Sai.
    /// </summary>
    public static bool IsSlotValid(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
        => ValidateSlot(i, requestCtx, timeline) == ValidationReason.Valid;

    /// <summary>
    /// PHƯƠNG THỨC CHÂN LÝ: trả về <see cref="ValidationReason"/> cho ô Index (i).
    /// Hard Constraint (L1, L2, tầng per-staff) áp MỌI bối cảnh; các luật xếp mềm (L3 Golden Hour,
    /// L7/L8 chống phân mảnh) CHỈ áp cho <see cref="BookingContext.SelfBooking"/>.
    ///
    /// Tầng per-staff: online (<c>TargetStaffId == null</c>) hợp lệ khi ∃ thợ ĐÚNG NĂNG LỰC còn rảnh
    /// trọn khối active; admin kéo-thả (<c>TargetStaffId</c> có giá trị) soi ĐÚNG thợ đích.
    /// </summary>
    public static ValidationReason ValidateSlot(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
    {
        bool isSelfBooking = requestCtx.Context == BookingContext.SelfBooking;
        var seg = requestCtx.NewServiceSegment;

        // LUẬT 1: Phòng thủ thời gian quá khứ
        if (i <= requestCtx.CutoffBlockIdx) return ValidationReason.PastCutoff;

        // LUẬT 2: Quy tắc giờ đóng cửa (toàn ca không vượt biên ngày)
        if (i + seg.TotalBlocks > TotalBlocksInDay) return ValidationReason.AfterClosingTime;

        int latestValidBlockIdx = TotalBlocksInDay - seg.TotalBlocks;

        // LUẬT 3 (CHỈ KHÁCH ONLINE): Khung giờ vàng cho ca siêu lớn
        if (isSelfBooking &&
            seg.TotalBlocks >= SalonConfigConstants.GoldenHourThresholdBlocks &&
            i != SalonConfigConstants.MorningAnchorBlock && i != SalonConfigConstants.AfternoonAnchorBlock &&
            i != latestValidBlockIdx)
            return ValidationReason.GoldenHourViolation;

        // ==========================================
        // ⚔️ TẦNG 2: PER-STAFF — phải có thợ ĐÚNG NĂNG LỰC còn rảnh trọn khối active (Hard Constraint, áp cả Admin)
        // ==========================================
        bool needCutting = requestCtx.ServiceTimeConfig.IsCutting;
        bool needChemical = requestCtx.ServiceTimeConfig.IsChemical;

        if (requestCtx.TargetStaffId is Guid targetId)
        {
            // ADMIN kéo-thả vào 1 cột cụ thể -> soi đúng thân thợ đích
            var target = timeline.Staff.FirstOrDefault(s => s.StaffId == targetId);
            if (target is null || !Matches(target, needCutting, needChemical))
                return ValidationReason.StaffNotCapable;
            if (!IsBodyFree(target.Busy, i, seg))
                return ValidationReason.StaffColumnBusy;
        }
        else
        {
            // ONLINE -> cần ∃ ít nhất 1 ứng viên hợp vai còn rảnh trọn khối active
            bool anyFree = timeline.Staff.Any(s => Matches(s, needCutting, needChemical) && IsBodyFree(s.Busy, i, seg));
            if (!anyFree) return ValidationReason.NoCapableStaffFree;
        }

        // ==========================================
        // LUẬT 7 & 8: CHỐNG PHÂN MẢNH LỊCH — CHỈ ÁP CHO KHÁCH ONLINE.
        // "Ô bận" = có BẤT KỲ thợ nào đang kẹt (AnyBusy) — giữ đúng hành vi luật cũ trên mô hình per-staff.
        // ==========================================
        if (isSelfBooking)
        {
            // Nhánh 1: Quét sang trái (Before) - chỉ chặn nếu chạm một ca bận khác
            int blocksBefore = 0;
            int checkIdx = i - 1;
            while (checkIdx >= 0 && !timeline.AnyBusy(checkIdx))
            {
                blocksBefore++;
                checkIdx--;
            }
            if (blocksBefore == SalonConfigConstants.DeadGapBlocks && checkIdx >= 0) return ValidationReason.CreatesDeadGap;

            // Nhánh 2: Quét sang phải (After) - chỉ chặn nếu bị ca bận phía sau chặn đuôi
            int blocksAfter = 0;
            int checkAfterIdx = i + seg.TotalBlocks;
            while (checkAfterIdx < TotalBlocksInDay && !timeline.AnyBusy(checkAfterIdx))
            {
                blocksAfter++;
                checkAfterIdx++;
            }
            if (blocksAfter == SalonConfigConstants.DeadGapBlocks && checkAfterIdx < TotalBlocksInDay) return ValidationReason.CreatesDeadGap;

            // LUẬT 8: Ca nhỏ đặt trước >3 ngày không được nhảy vào giữa khoảng trống mênh mông >= 4 tiếng
            if (seg.TotalBlocks < SalonConfigConstants.SmallServiceMaxBlocks &&
                requestCtx.DaysUntilBooking > SalonConfigConstants.FarBookingDaysThreshold)
            {
                int totalContinuousGap = blocksBefore + seg.TotalBlocks + blocksAfter;
                if (totalContinuousGap >= SalonConfigConstants.HugeGapBlocks && blocksBefore > 0 && blocksAfter > 0)
                {
                    return ValidationReason.FarFutureBigGap;
                }
            }
        }

        // Vượt toàn bộ tầng gác cổng -> Slot hợp lệ hoàn hảo!
        return ValidationReason.Valid;
    }

    /// <summary>
    /// AUTO-GÁN THỢ (luồng online): chọn thợ ĐÚNG NĂNG LỰC ít tải nhất còn rảnh trọn khối active tại slot i.
    /// Sắp xếp deterministic <c>(Σ tải asc, StaffId asc)</c> để tái lập được giữa các tiến trình.
    /// Trả về null nếu không thợ nào hợp vai còn rảnh (call-site coi như slot đã đầy).
    /// </summary>
    public static Guid? SelectLeastLoadedFreeStaff(int i, BookingRequestCtx requestCtx, TimeLinesCtx timeline)
    {
        bool needCutting = requestCtx.ServiceTimeConfig.IsCutting;
        bool needChemical = requestCtx.ServiceTimeConfig.IsChemical;
        var seg = requestCtx.NewServiceSegment;

        var pick = timeline.Staff
            .Where(s => Matches(s, needCutting, needChemical) && IsBodyFree(s.Busy, i, seg))
            .OrderBy(s => Load(s.Busy))
            .ThenBy(s => s.StaffId)
            .FirstOrDefault();

        return pick?.StaffId;
    }

    // ==========================================================
    // HELPERS NỘI BỘ
    // ==========================================================

    /// <summary>Đánh dấu bận pha Service + Styling cho 1 thân thợ (pha Ủ ở giữa để RẢNH).</summary>
    private static void MarkBusy(int[] busy, int startBlock, AppointmentTimeSegment seg)
    {
        for (int b = 0; b < seg.ServiceBlocks; b++)
        {
            int idx = startBlock + b;
            if (idx >= 0 && idx < TotalBlocksInDay) busy[idx]++;
        }

        int stylingStart = startBlock + seg.ServiceBlocks + seg.WaitingBlocks;
        for (int b = 0; b < seg.StylingBlocks; b++)
        {
            int idx = stylingStart + b;
            if (idx >= 0 && idx < TotalBlocksInDay) busy[idx]++;
        }
    }

    /// <summary>
    /// Thân thợ có RẢNH trọn khối active (Service + Styling) khi ca đặt tại startBlock không?
    /// PUBLIC để client Scheduler (SchedulerCoordinator) tái dùng -> preview per-staff KHỚP 100% chân lý server.
    /// </summary>
    public static bool IsBodyFree(int[] busy, int startBlock, AppointmentTimeSegment seg)
    {
        for (int b = 0; b < seg.ServiceBlocks; b++)
        {
            int idx = startBlock + b;
            if (idx < 0 || idx >= TotalBlocksInDay || busy[idx] > 0) return false;
        }

        int stylingStart = startBlock + seg.ServiceBlocks + seg.WaitingBlocks;
        for (int b = 0; b < seg.StylingBlocks; b++)
        {
            int idx = stylingStart + b;
            if (idx < 0 || idx >= TotalBlocksInDay || busy[idx] > 0) return false;
        }

        return true;
    }

    /// <summary>Thợ có ĐỦ NĂNG LỰC cho dịch vụ không: cắt cần iscutting, hóa chất cần ischemical, generic thì mọi thợ.</summary>
    private static bool Matches(StaffTimeline s, bool needCutting, bool needChemical)
        => (!needCutting || s.IsCutting) && (!needChemical || s.IsChemical);

    private static int Load(int[] busy)
    {
        int total = 0;
        for (int b = 0; b < busy.Length; b++) total += busy[b];
        return total;
    }

    /// <summary>Chọn thân thợ gánh 1 ca chưa gán (Warteliste): ứng viên hợp vai, ưu tiên còn rảnh + ít tải nhất.</summary>
    private static StaffTimeline? PickHostForUnassigned(
        List<StaffTimeline> staff, int startBlock, AppointmentTimeSegment seg, bool needCutting, bool needChemical)
    {
        var candidates = staff.Where(s => Matches(s, needCutting, needChemical)).ToList();
        if (candidates.Count == 0) return null;

        var free = candidates
            .Where(s => IsBodyFree(s.Busy, startBlock, seg))
            .OrderBy(s => Load(s.Busy))
            .ThenBy(s => s.StaffId)
            .FirstOrDefault();
        if (free is not null) return free;

        // Không thân nào rảnh -> ép lên ít tải nhất (over-count phòng thủ, không bao giờ under-report)
        return candidates.OrderBy(s => Load(s.Busy)).ThenBy(s => s.StaffId).First();
    }
}
