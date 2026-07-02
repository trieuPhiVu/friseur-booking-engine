using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IHairServiceRepository
{
    Task<Result<IReadOnlyList<HairService>>> GetAllAsync();
    // Chỉ lấy cấu hình thời gian thô của dịch vụ
    Task<Result<ServiceTimeConfig?>> GetServiceTimeConfigAsync(Guid serviceId, CancellationToken cancellationToken = default);
}