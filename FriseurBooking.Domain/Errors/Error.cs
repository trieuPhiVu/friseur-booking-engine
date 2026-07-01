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

    // Lỗi khi bốc cấu hình thời gian của Dịch vụ
    public static readonly Error ServiceTimeConfigFetchFailed = new(
        "Repo.Service.TimeConfigFetchFailed", 
        "Fehler beim Laden der Service-Zeitkonfiguration." // Tiếng Đức cho anh Hưng đọc hoặc "Lỗi khi lấy cấu hình thời gian dịch vụ"
    );

    // Lỗi khi quét danh sách lịch bận của ngày
    public static readonly Error ExistingAppointmentsFetchFailed = new(
        "Repo.Appointment.ExistingFetchFailed", 
        "Fehler beim Laden der bestehenden Termine für diesen Tag." // "Lỗi khi lấy danh sách lịch hẹn hiện tại trong ngày"
    );

    public static readonly Error CustomerUpsertFailed = new(
        "Repo.Customer.UpsertFailed",
        "Fehler beim Upsert der bestehenden Customer Info.");
}

public static class CustomerErrors
{
    // --- (FACTORY VALIDATION ERRORS) ---
    public static readonly Error InvalidName = new(
        "Customer.InvalidName",
        "Der Name darf nicht leer sein oder nur aus Leerzeichen bestehen." // Tên không được để trống hoặc chỉ chứa khoảng trắng
    );

    public static readonly Error NameTooShort = new(
        "Customer.NameTooShort",
        "Der Name ist zu kurz. Er muss mindestens 2 Zeichen lang sein." // Tên quá ngắn, phải từ 2 ký tự trở lên
    );

    public static readonly Error InvalidPhone = new(
        "Customer.InvalidPhone",
        "Die Telefonnummer ist ungültig oder fehlt." // Số điện thoại không hợp lệ hoặc bị thiếu
    );

    public static readonly Error InvalidEmail = new(
        "Customer.InvalidEmail",
        "Die E-Mail-Adresse hat ein ungültiges Format." // Định dạng địa chỉ Email không hợp lệ
    );
    
    public static readonly Error InvalidNoShowCount = new(
        "Customer.InvalidNoShowCount",
        "Die Anzahl der nicht wahrgenommenen Termine (No-Show) darf nicht negativ sein." // Số lần No-Show không được là số âm
    );


    // --- (BUSINESS LOGIC ERRORS) ---

    // Lỗi chí mạng khi khách bùng lịch quá 3 lần dính Blacklist, API 3 sẽ gọi con lỗi này để chặn đứng đặt lịch
    public static readonly Error AccountBlacklisted = new(
        "Customer.AccountBlacklisted",
        "Buchung abgelehnt. Dieses Konto wurde aufgrund zu vieler verpasster Termine gesperrt." // Đặt lịch bị từ chối. Tài khoản này đã bị khóa do bỏ hẹn quá nhiều lần.
    );
}