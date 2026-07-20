using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IStaffService
{
    /// <summary>
    /// Nạp danh sách thợ THẬT đang hoạt động để dựng cột Live Scheduler.
    /// Tách hẳn khỏi luồng Timeline: cột thợ không còn phụ thuộc việc ngày đó có ca hay không.
    /// </summary>
    Task<Result<IReadOnlyList<StaffDto>>> GetActiveStaffAsync(CancellationToken cancellationToken = default);
}
