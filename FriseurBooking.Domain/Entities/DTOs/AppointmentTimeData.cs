namespace FriseurBooking.Domain.Entities.DTOs;

// DTO tinh gọn cho thuật toán dựng timeline tải. StaffId để Engine gán tải vào ĐÚNG THỢ
// (per-staff timeline); Guid.Empty = ca Warteliste chưa gán thợ thật.
public record AppointmentTimeData(
    DateTime StartTime,
    DateTime ServiceEnd,
    DateTime WaitingEnd,
    DateTime EndTime,
    bool IsChemical,
    bool IsCutting,
    Guid StaffId
);
