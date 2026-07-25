using System.Data;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using FriseurBooking.Domain.Services;
using FriseurBooking.Domain.ValueObjects;

namespace FriseurBooking.Application.Services;

// Primary Constructor: tiêm Repository bốc dữ liệu + IHairServiceRepository (cấu hình thời gian dịch vụ)
// + IDbConnectionFactory (mở Serializable Transaction cho kéo-thả) + IDateTimeProvider để mượn đúng
// múi giờ Europe/Berlin (đã bọc DST) của hệ thống -> tránh hardcode, dễ mock khi test.
public class AppointmentService(
    IAppointmentRepository appointmentRepository,
    IHairServiceRepository hairServiceRepository,
    IStaffRepository staffRepository,
    ICustomerRepository customerRepository,
    IDbConnectionFactory connectionFactory,
    IDateTimeProvider dateTimeProvider) : IAppointmentService
{
    // Trần cho phép quét trong 1 lần đọc Timeline. Daily cố định 1 ngày nên luôn an toàn,
    // nhưng để sẵn hằng số này thì mai mốt mở Weekly/Custom View không lo quét sập DB.
    private const int MaxScanRangeDays = 7;

    public async Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetDailyTimelineAsync(DateOnly targetDate,
        CancellationToken cancellationToken)
    {
        try
        {
            // ==========================================================
            // BƯỚC 1: PHÂN TÍCH BIÊN ĐỘ MÚI GIỜ (BOUNDARY ANALYSIS)
            // Ghim mốc 00:00:00 đầu ngày & 23:59:59.9999999 sát trần cuối ngày
            // theo giờ treo tường Berlin, rồi quy đổi ngược về UTC để Postgres quét Index.
            // ==========================================================
            var berlinZone = dateTimeProvider.BerlinTimeZone;

            // ConvertTimeToUtc trả về DateTime Kind=Utc (tự bù DST chuẩn từng mốc);
            // ghim thẳng offset TimeSpan.Zero cho đúng bản chất "đây là mốc UTC".
            DateTimeOffset ToUtcOffset(DateTime berlinLocal) =>
                new(TimeZoneInfo.ConvertTimeToUtc(berlinLocal, berlinZone), TimeSpan.Zero);

            // Dùng TimeOnly.MaxValue để không hụt phần giây lẻ cuối ngày (23:59:59.9999999),
            // tránh lọt ca walk-in bị ép chốt sát trần khi Repo quét a.starttime <= @EndUtc.
            var startUtc = ToUtcOffset(targetDate.ToDateTime(TimeOnly.MinValue));
            var endUtc = ToUtcOffset(targetDate.ToDateTime(TimeOnly.MaxValue));

            // ==========================================================
            // BƯỚC 2: GÁC CỔNG HIỆU NĂNG (PERFORMANCE GUARD)
            // Chặn từ xa các yêu cầu quét khoảng quá rộng làm nghẽn DB.
            // ==========================================================
            if ((endUtc - startUtc).TotalDays > MaxScanRangeDays)
            {
                return Result<IReadOnlyList<AppointmentTimelineDto>>.Failure(
                    ServiceErrors.TimelineRangeTooLarge);
            }

            // ==========================================================
            // BƯỚC 3: GỌI XUỐNG REPOSITORY với biên độ UTC chuẩn
            // ==========================================================
            var repoResult =
                await appointmentRepository.GetTimelineAppointmentsAsync(startUtc, endUtc, cancellationToken);

            // ==========================================================
            // BƯỚC 4: BỌC LÓT RESULT PATTERN
            // Repo lỗi -> nâng lên mã lỗi tầng Service cho UI hiển thị thân thiện;
            // thành công -> đổ thẳng dữ liệu phẳng về cho Blazor render.
            // ==========================================================
            if (repoResult.IsFailure)
            {
                return Result<IReadOnlyList<AppointmentTimelineDto>>.Failure(
                    $"{ServiceErrors.TimelineFetchFailed.Description} | Repo: {repoResult.Message}",
                    ServiceErrors.TimelineFetchFailed);
            }

            return Result<IReadOnlyList<AppointmentTimelineDto>>.Success(
                repoResult.Value ?? []);
        }
        catch (Exception ex)
        {
            // Phòng thủ tầng điều phối: gói mọi sự cố bất ngờ (quy đổi giờ, null...) vào Result chuẩn
            return Result<IReadOnlyList<AppointmentTimelineDto>>.Failure(
                $"{ServiceErrors.TimelineFetchFailed.Description} | Details: {ex.Message}",
                ServiceErrors.TimelineFetchFailed);
        }
    }

    public async Task<Result> ReassignAndRescheduleAsync(Guid appointmentId, Guid staffId,
        DateTimeOffset newStartTime, CancellationToken cancellationToken = default)
    {
        // ==========================================
        // 📑 BƯỚC 1: GÁC CỔNG ĐẦU VÀO
        // ==========================================
        if (appointmentId == Guid.Empty)
        {
            return Result.Failure(AppointmentErrors.NotFound);
        }

        if (staffId == Guid.Empty)
        {
            // Kéo-thả chỉ đổ vào cột 1 thợ thật; Guid.Empty (Sảnh chờ) không phải đích hợp lệ
            return Result.Failure(StaffErrors.InvalidStaffId);
        }

        // ==========================================
        // 🧼 BƯỚC 2: GỌT RỬA & CHUẨN HÓA MÚI GIỜ (mirror CreateBookingAsync)
        // ==========================================
        var berlinZone = dateTimeProvider.BerlinTimeZone;
        var berlinTimeOffset = TimeZoneInfo.ConvertTime(newStartTime, berlinZone);
        var targetDate = DateOnly.FromDateTime(berlinTimeOffset.DateTime);

        // Gọt sạch giây/mili trên kim đồng hồ Đức rồi quy về UTC để đối chiếu block + ghi TIMESTAMPTZ
        var sanitizedBerlinTime = new DateTime(
            berlinTimeOffset.Year, berlinTimeOffset.Month, berlinTimeOffset.Day,
            berlinTimeOffset.Hour, berlinTimeOffset.Minute, 0, 0, DateTimeKind.Unspecified);
        var sanitizedStartTimeUtc = TimeZoneInfo.ConvertTimeToUtc(sanitizedBerlinTime, berlinZone);

        // ==========================================
        // ⚡ BƯỚC 3: MỞ SERIALIZABLE TRANSACTION
        // ==========================================
        await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        try
        {
            // ==========================================
            // 🔒 BƯỚC 4: BỐC + KHÓA DÒNG CA ĐANG KÉO (FOR UPDATE trong tx)
            // ==========================================
            var appointmentResult =
                await appointmentRepository.GetByIdAsync(appointmentId, transaction, cancellationToken);
            if (appointmentResult.IsFailure)
            {
                return Result.Failure(appointmentResult.ErrorInfo);
            }

            var appointment = appointmentResult.Value!;

            // ==========================================
            // 🧠 BƯỚC 5: ĐỌC CẤU HÌNH THỜI GIAN 3-PHASE THEO DỊCH VỤ CỦA CHÍNH CA
            // ==========================================
            var serviceTimeConfigResult =
                await hairServiceRepository.GetServiceTimeConfigAsync(appointment.ServiceId, cancellationToken);
            if (serviceTimeConfigResult.IsFailure)
            {
                return Result.Failure(serviceTimeConfigResult.ErrorInfo);
            }

            var serviceTimeConfig = serviceTimeConfigResult.Value!;
            var newServiceSegment = AppointmentTimeSegment.CreateFromMinutes(
                serviceTimeConfig.ServiceMinutes,
                serviceTimeConfig.WaitingMinutes,
                serviceTimeConfig.StylingMinutes,
                serviceTimeConfig.BufferMinutes);

            // ==========================================
            // 📐 BƯỚC 6: DỰNG TIMELINE TẢI CẢ TIỆM, LOẠI CHÍNH CA ĐANG KÉO (chống self-collision)
            // ==========================================
            var existingAppointmentsResult =
                await appointmentRepository.GetExistingAppointmentsAsync(targetDate, appointmentId, cancellationToken);
            if (existingAppointmentsResult.IsFailure)
            {
                return Result.Failure(existingAppointmentsResult.ErrorInfo);
            }

            // Bốc roster thợ thật (kèm năng lực) để Engine dựng timeline PER-STAFF
            var staffResult = await staffRepository.GetActiveStaffAsync(cancellationToken);
            if (staffResult.IsFailure)
            {
                return Result.Failure(staffResult.ErrorInfo);
            }

            var roster = staffResult.Value
                .Select(s => new StaffCapability(s.Id, s.IsCutting, s.IsChemical))
                .ToList();

            var timelinesCtx = BookingEngine.BuildTimelines(existingAppointmentsResult.Value!, roster);

            // Bối cảnh gác cổng dành riêng cho LỄ TÂN (khác khách online): KHÔNG áp 45p Lead Time.
            // Chỉ chặn kéo lùi ca về quá khứ -> mốc chặn = block của giờ hiện tại nước Đức.
            DateTime berlinNow = dateTimeProvider.GetBerlinNow();
            DateOnly berlinToday = DateOnly.FromDateTime(berlinNow);

            int cutoffBlockIdx = -1;
            if (targetDate == berlinToday)
            {
                cutoffBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.FromDateTime(berlinNow));
            }

            int daysUntilBooking = targetDate.DayNumber - berlinToday.DayNumber;

            var reqCtx = new BookingRequestCtx(
                CutoffBlockIdx: cutoffBlockIdx,
                DaysUntilBooking: daysUntilBooking,
                ServiceTimeConfig: serviceTimeConfig,
                NewServiceSegment: newServiceSegment,
                // ADMIN OVERRIDE: Anh Chủ / Lễ tân thao tác tay -> thả lỏng L3 (Golden Hour) + L7/L8 (chống phân mảnh).
                // Chỉ còn gác Hard Constraint thực tế: cutoff quá khứ, giờ đóng cửa, per-staff (năng lực + va chạm thân).
                Context: BookingContext.AdminOverride,
                // Kéo vào 1 cột thợ CỤ THỂ -> Engine soi ĐÚNG thân thợ đó (năng lực + rảnh trọn khối),
                // khớp check per-column của client. Guid.Empty (thả về Sảnh chờ) để null -> AssignStaff sẽ chặn (InvalidStaffId).
                TargetStaffId: staffId == Guid.Empty ? null : staffId
            );

            // ==========================================
            // 🚦 BƯỚC 7: RE-VALIDATE SLOT — lấy LÝ DO cụ thể để toast nói rõ vì sao chặn
            // ==========================================
            int targetBlockIdx =
                AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.FromDateTime(sanitizedBerlinTime));
            var slotReason = BookingEngine.ValidateSlot(targetBlockIdx, reqCtx, timelinesCtx);
            if (slotReason != ValidationReason.Valid)
            {
                var error = AppointmentErrors.FromReason(slotReason);
                return Result.Failure(error.Description, error);
            }

            // ==========================================
            // 🧍 BƯỚC 7.5: HARD CONSTRAINT — CẤM TRÙNG LỊCH CÙNG 1 KHÁCH (Ticket 03B)
            // BookingEngine thuần density-array không biết CustomerId -> chân lý này đặt ở Application layer.
            // Nằm TRONG Serializable tx: check + ghi là 1 khối nguyên tử, chống 2 lễ tân kéo chồng khách cùng lúc.
            // ==========================================
            // Reschedule tịnh tiến NGUYÊN KHỐI -> độ dài bảo toàn; suy end mới = start mới + duration hiện tại.
            var appointmentDuration = appointment.EndTime - appointment.StartTime;
            var newEndTimeUtc = sanitizedStartTimeUtc + appointmentDuration;
            var overlapResult = await appointmentRepository.HasCustomerOverlapAsync(
                appointment.CustomerId, sanitizedStartTimeUtc, newEndTimeUtc,
                excludeAppointmentId: appointmentId, transaction, cancellationToken);
            if (overlapResult.IsFailure)
            {
                return Result.Failure(overlapResult.ErrorInfo);
            }

            if (overlapResult.Value)
            {
                return Result.Failure(
                    AppointmentErrors.CustomerDoubleBooked.Description,
                    AppointmentErrors.CustomerDoubleBooked);
            }

            // ==========================================
            // ✍️ BƯỚC 8: ĐỔI TRẠNG THÁI QUA HÀNH VI DOMAIN (gán thợ + tịnh tiến 3 pha)
            // ==========================================
            var assignResult = appointment.AssignStaff(staffId);
            if (assignResult.IsFailure)
            {
                return Result.Failure(assignResult.ErrorInfo);
            }

            var rescheduleResult = appointment.Reschedule(sanitizedStartTimeUtc);
            if (rescheduleResult.IsFailure)
            {
                return Result.Failure(rescheduleResult.ErrorInfo);
            }

            // ==========================================
            // 💾 BƯỚC 9: GHI XUỐNG DB + COMMIT
            // ==========================================
            var updateResult =
                await appointmentRepository.UpdateAppointmentAsync(appointment, transaction, cancellationToken);
            if (updateResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure(updateResult.ErrorInfo);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception)
        {
            // Phòng thủ giây cuối nếu đứt mạng vật lý giữa chừng lúc đang ghi
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<Result> ChangeStatusAsync(
        Guid appointmentId,
        string newStatus,
        CancellationToken cancellationToken = default)
    {
        // ==========================================
        // 📑 BƯỚC 1: GÁC CỔNG ĐẦU VÀO
        // ==========================================
        if (appointmentId == Guid.Empty)
        {
            return Result.Failure(AppointmentErrors.NotFound);
        }

        if (string.IsNullOrWhiteSpace(newStatus))
        {
            return Result.Failure(AppointmentErrors.InvalidStatusTransition);
        }

        // ==========================================
        // ⚡ BƯỚC 2: MỞ SERIALIZABLE TRANSACTION
        // ==========================================
        await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        try
        {
            // ==========================================
            // 🔒 BƯỚC 3: BỐC CA HẸN RA KIỂM TRA (FOR UPDATE trong tx)
            // ==========================================
            var appointmentResult =
                await appointmentRepository.GetByIdAsync(appointmentId, transaction, cancellationToken);
            if (appointmentResult.IsFailure)
            {
                return Result.Failure(appointmentResult.ErrorInfo);
            }

            var appointment = appointmentResult.Value!;

            // ==========================================
            // 🧠 BƯỚC 4: THỰC HIỆN ĐỔI TRẠNG THÁI BẰNG HÀNH VI DOMAIN (05A)
            // ==========================================
            Result domainResult = newStatus switch
            {
                "Done" => appointment.MarkAsDone(),
                "NoShow" => appointment.MarkAsNoShow(),
                "Cancelled" => appointment.Cancel(),
                _ => Result.Failure(AppointmentErrors.InvalidStatusTransition)
            };

            if (domainResult.IsFailure)
            {
                return domainResult; // Domain chặn (VD: ca Done rồi không cho Cancel)
            }

            // ==========================================
            // 💾 BƯỚC 5: GHI STATUS MỚI XUỐNG DB (05B)
            // ==========================================
            var updateStatusResult = await appointmentRepository.UpdateStatusAsync(
                appointmentId,
                transaction,
                appointment.Status,
                cancellationToken);

            if (updateStatusResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure(updateStatusResult.ErrorInfo);
            }

            // ==========================================
            // 🧍 BƯỚC 6: GÁC CỔNG NO-SHOW — TĂNG PHẠT KHÁCH THẬT (Chống phình Sentinel Walk-in)
            // ==========================================
            if (appointment.Status == "NoShow" && appointment.CustomerId != BookingService.WalkInCustomerId)
            {
                var incrementResult = await customerRepository.IncrementNoShowAsync(
                    appointment.CustomerId,
                    transaction,
                    cancellationToken);

                if (incrementResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure(incrementResult.ErrorInfo);
                }
            }

            // ==========================================
            // ✍️ BƯỚC 7: COMMIT GIAO DỊCH
            // ==========================================
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception)
        {
            // Phòng thủ giây cuối nếu đứt mạng vật lý giữa chừng lúc đang ghi
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}