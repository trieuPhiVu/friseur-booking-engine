namespace FriseurBooking.Domain.Entities.DTOs;

// Roster gọn (chỉ định danh + năng lực) mà tầng Application bơm vào Engine để dựng
// per-staff timeline & lọc ứng viên. Tách khỏi StaffDto (vốn mang cả field hiển thị)
// để giữ BookingEngine thuần, không phụ thuộc thứ dùng cho UI.
public record StaffCapability(Guid StaffId, bool IsCutting, bool IsChemical);
