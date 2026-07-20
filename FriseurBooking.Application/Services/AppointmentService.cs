using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Services;

// Primary Constructor: tiêm Repository bốc dữ liệu + IDateTimeProvider để mượn đúng
// múi giờ Europe/Berlin (đã bọc DST) của hệ thống -> tránh hardcode, dễ mock khi test.
public class AppointmentService(
    IAppointmentRepository appointmentRepository,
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
}
