using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IStaffRepository
{
    /// <summary>
    /// Bốc danh sách thợ THẬT đang hoạt động (isactive = TRUE) để dựng cột Timeline.
    /// Loại trừ thợ ảo "Warteliste" (id = Guid.Empty) vốn là Sảnh chờ, không phải cột thợ.
    /// </summary>
    Task<Result<IReadOnlyList<StaffDto>>> GetActiveStaffAsync(CancellationToken cancellationToken = default);
}