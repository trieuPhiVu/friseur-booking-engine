namespace FriseurBooking.Domain.Entities.DTOs;

/// <summary>
/// DTO phẳng của một người thợ THẬT dùng để dựng CỘT trên Live Scheduler.
/// Tách khỏi dữ liệu ca hẹn: nhờ vậy lưới vẫn vẽ đủ cột thợ kể cả ngày chưa có ca nào
/// (hoặc ca nằm hết ở Sảnh chờ Warteliste). Chỉ mang thông tin hiển thị đầu cột.
/// </summary>
public record StaffDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = null!;

    // Chức danh hiển thị dưới tên cột (VD: Meister, Farbspezialistin)
    public string Title { get; init; } = null!;

    // Năng lực xếp lane (Scripts0008): Engine lọc ứng viên theo cờ này khớp cờ dịch vụ.
    // iscutting -> nhận ca cắt; ischemical -> nhận ca hóa chất; cả hai false -> chỉ ca generic.
    public bool IsCutting { get; init; }
    public bool IsChemical { get; init; }
}