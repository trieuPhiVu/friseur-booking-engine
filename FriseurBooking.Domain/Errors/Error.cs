namespace FriseurBooking.Domain.Errors;

public record Error(string Code, string Description)
{
    public static readonly Error None = new(string.Empty, string.Empty);
}
public static class HairServiceErrors
{
    public static readonly Error InvalidCategory = new(
        "Service.InvalidCategory", "Tên nhóm dịch vụ không được để trống.");

    public static readonly Error InvalidName = new(
        "Service.InvalidName", "Tên dịch vụ không được để trống.");

    public static readonly Error InvalidHairLength = new(
        "Service.InvalidHairLength", "Độ dài tóc phải thuộc một trong các loại: Kurz, Mittel, Lang, hoặc All.");

    public static readonly Error InvalidServiceMinutes = new(
        "Service.InvalidServiceMinutes", "Thời gian làm đợt 1 (bôi thuốc/cắt) phải lớn hơn 0 phút.");

    public static readonly Error InvalidTimeDuration = new(
        "Service.InvalidTimeDuration", "Thời gian chờ ngấm thuốc, tạo kiểu hoặc thời gian đệm không được phép âm.");

    public static readonly Error InvalidSlots = new(
        "Service.InvalidSlots", "Số lượng Slot chạy song song tối thiểu phải bằng 1.");
}

public static class RepoErrors
{
    public static readonly Error QueryServicesError = new("Repo.ServicesError", $"Lỗi truy vấn danh mục dịch vụ:");
}