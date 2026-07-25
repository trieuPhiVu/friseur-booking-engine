using System.Data;
using System.Data.Common;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IAppointmentRepository
{
    // Chỉ lấy các khoảng thời gian bận của các lịch hẹn đã chốt trong ngày.
    // excludeAppointmentId: loại chính ca đang được kéo-thả ra khỏi timeline (tránh ca tự-va-chạm chính nó khi re-validate).
    Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date, Guid? excludeAppointmentId = null, CancellationToken cancellationToken = default);
    Task<Result<Guid>> InsertAppointmentAsync(Appointment appointment, IDbTransaction transaction, CancellationToken cancellationToken = default);

    // Bốc trọn dữ liệu phẳng (INNER JOIN 4 bảng) trong khoảng thời gian vật lý để vẽ Live Scheduler Timeline
    Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetTimelineAppointmentsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

    // Bốc 1 lịch hẹn theo Id rồi rehydrate thành aggregate Appointment (phục vụ kéo-thả đổi thợ / xếp lại giờ).
    // transaction != null: khóa dòng bằng FOR UPDATE (pessimistic lock) để tránh 2 lễ tân thao tác cùng lúc trên 1 ca.
    Task<Result<Appointment>> GetByIdAsync(Guid id, IDbTransaction? transaction = null, CancellationToken cancellationToken = default);

    // Cập nhật thợ + 4 mốc 3-Phase của 1 ca đã có. BẮT BUỘC chạy trong Serializable Transaction do tầng Application cấp.
    Task<Result> UpdateAppointmentAsync(Appointment appointment, IDbTransaction transaction, CancellationToken cancellationToken = default);

    // HARD CONSTRAINT (Ticket 03B): 1 khách KHÔNG được có 2 ca chồng giờ (dù ở 2 cột thợ khác nhau).
    // Công thức interval-overlap CHUNG với Client (SchedulerCoordinator.HasCustomerOverlap): start < other.End && end > other.Start.
    // So trên mốc UTC (startUtc/endUtc đã sanitize). excludeAppointmentId: loại chính ca đang kéo (null khi tạo mới).
    // BẮT BUỘC chạy TRONG Serializable Transaction của reassign/create để check + ghi là 1 khối nguyên tử.
    Task<Result<bool>> HasCustomerOverlapAsync(Guid customerId, DateTime startUtc, DateTime endUtc,
        Guid? excludeAppointmentId, IDbTransaction transaction, CancellationToken cancellationToken = default);
    
    // Cập nhật trạng thái SchedulerBlock kèm điều kện guard để toàn vn State.
    Task<Result> UpdateStatusAsync(Guid id, IDbTransaction transaction, string newStatus, CancellationToken cancellationToken = default);
}