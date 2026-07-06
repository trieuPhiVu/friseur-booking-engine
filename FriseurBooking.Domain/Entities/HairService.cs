using FriseurBooking.Domain.Results;
using FriseurBooking.Domain.Errors;

namespace FriseurBooking.Domain.Entities;

public class HairService
{
    // --- PROPERTIES (Private Setter để đóng băng dữ liệu) ---
    public Guid Id { get; private set; }
    public string CategoryName { get; private set; }
    public string Name { get; private set; }
    public string HairLength { get; private set; } // 'Kurz', 'Mittel', 'Lang', 'All'
    public int ServiceMinutes { get; private set; }
    public int WaitingMinutes { get; private set; }
    public int StylingMinutes { get; private set; }
    public int BufferMinutes { get; private set; }
    public int MaxParallelSlots { get; private set; }
    public string? DisplayPrice { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsChemical { get; private set; }
    public bool IsCutting { get; private set; }

    // --- CONSTRUCTOR CHÍNH (Được bọc lót bởi Guard Clauses) ---
    private HairService(
        Guid id, 
        string categoryName, 
        string name, 
        string hairLength, 
        int serviceMinutes, 
        int waitingMinutes, 
        int stylingMinutes, 
        int bufferMinutes, 
        int maxParallelSlots, 
        string? displayPrice, 
        int sortOrder,
        bool isChemical,
        bool isCutting)
    {
        Id = id;
        CategoryName = categoryName;
        Name = name;
        HairLength = hairLength;
        ServiceMinutes = serviceMinutes;
        WaitingMinutes = waitingMinutes;
        StylingMinutes = stylingMinutes;
        BufferMinutes = bufferMinutes;
        MaxParallelSlots = maxParallelSlots;
        DisplayPrice = displayPrice;
        SortOrder = sortOrder;
        IsChemical = isChemical;
        IsCutting = isCutting;
    }

    // --- FACTORY METHOD: Chốt chặn phòng thủ tối thượng ---
    public static Result<HairService> Create(
        Guid id,
        string categoryName,
        string name,
        string hairLength,
        int serviceMinutes,
        int waitingMinutes,
        int stylingMinutes,
        int bufferMinutes,
        int maxParallelSlots,
        string? displayPrice,
        int sortOrder,
        bool isChemical,
        bool isCutting)
    {
        // Phòng thủ chuỗi trống
        if (string.IsNullOrWhiteSpace(categoryName))
            return Result<HairService>.Failure(HairServiceErrors.InvalidCategory);
            
        if (string.IsNullOrWhiteSpace(name))
            return Result<HairService>.Failure(HairServiceErrors.InvalidName);

        // Phòng thủ độ dài tóc (Chuẩn hóa chữ hoa chữ thường nếu cần, so khớp mảng tĩnh)
        var validLengths = new[] { "Kurz", "Mittel", "Lang", "All" };
        if (!validLengths.Contains(hairLength))
            return Result<HairService>.Failure(HairServiceErrors.InvalidHairLength);

        // Phòng thủ logic các mốc thời gian
        if (serviceMinutes <= 0)
            return Result<HairService>.Failure(HairServiceErrors.InvalidServiceMinutes);
            
        if (waitingMinutes < 0 || stylingMinutes < 0 || bufferMinutes < 0)
            return Result<HairService>.Failure(HairServiceErrors.InvalidTimeDuration);

        if (maxParallelSlots <= 0)
            return Result<HairService>.Failure(HairServiceErrors.InvalidSlots);

        // Nếu tất cả cửa ải phòng thủ đều qua, tiến hành tạo Object an toàn
        var hairService = new HairService(
            id == Guid.Empty ? Guid.NewGuid() : id,
            categoryName.Trim(),
            name.Trim(),
            hairLength,
            serviceMinutes,
            waitingMinutes,
            stylingMinutes,
            bufferMinutes,
            maxParallelSlots,
            displayPrice?.Trim(),
            sortOrder,
            isChemical,
            isCutting
        );

        return Result<HairService>.Success(hairService);
    }

    // --- DOMAIN BEHAVIOR (Hàm nghiệp vụ) ---
    // Ví dụ sau này anh Hưng muốn cập nhật giá hiển thị, ảnh phải gọi qua hàm này chứ không được set trực tiếp
    public void UpdateDisplayPrice(string? newPrice)
    {
        DisplayPrice = newPrice?.Trim();
    }
}