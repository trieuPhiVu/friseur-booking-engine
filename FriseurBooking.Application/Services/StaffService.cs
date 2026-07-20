using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Services;

// Primary Constructor: tiêm repository bốc thợ. Service mỏng — chỉ điều phối + bọc lót Result,
// không đụng I/O trực tiếp (giữ hướng phụ thuộc Domain <- Application <- Infrastructure).
public class StaffService(IStaffRepository staffRepository) : IStaffService
{
    public async Task<Result<IReadOnlyList<StaffDto>>> GetActiveStaffAsync(CancellationToken cancellationToken)
    {
        try
        {
            var repoResult = await staffRepository.GetActiveStaffAsync(cancellationToken);

            // Repo lỗi -> nâng lên mã lỗi tầng Service cho UI hiển thị thân thiện.
            if (repoResult.IsFailure)
            {
                return Result<IReadOnlyList<StaffDto>>.Failure(
                    $"{ServiceErrors.StaffFetchFailed.Description} | Repo: {repoResult.Message}",
                    ServiceErrors.StaffFetchFailed);
            }

            return Result<IReadOnlyList<StaffDto>>.Success(repoResult.Value ?? []);
        }
        catch (Exception ex)
        {
            // Phòng thủ tầng điều phối: gói mọi sự cố bất ngờ vào Result chuẩn hệ thống.
            return Result<IReadOnlyList<StaffDto>>.Failure(
                $"{ServiceErrors.StaffFetchFailed.Description} | Details: {ex.Message}",
                ServiceErrors.StaffFetchFailed);
        }
    }
}