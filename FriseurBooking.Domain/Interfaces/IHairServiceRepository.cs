using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IHairServiceRepository
{
    Task<Result<IReadOnlyList<HairService>>> GetAllAsync();
    // Chỉ lấy cấu hình thời gian thô của dịch vụ
    Task<Result<ServiceTimeConfig?>> GetServiceTimeConfigAsync(Guid serviceId);
    
    // Chỉ lấy các khoảng thời gian bận của các lịch hẹn đã chốt trong ngày
    Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date);
}