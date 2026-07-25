using FriseurBooking.Domain.Enums;

namespace FriseurBooking.Domain.Errors;

public record Error(string Code, string Description)
{
    public static readonly Error None = new(string.Empty, string.Empty);
    public static readonly Error ValidationError = new(
        "Validation.InvalidInput",
        "Die eingegebenen Daten sind ungültig." // Tiếng Đức: Dữ liệu nhập vào không hợp lệ.
    );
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

    // Lỗi khi bốc dữ liệu phẳng vẽ Live Scheduler Timeline (INNER JOIN 4 bảng)
    public static readonly Error TimelineAppointmentsFetchFailed = new(
        "Repo.Appointment.TimelineFetchFailed",
        "Fehler beim Laden der Termin-Timeline für den ausgewählten Zeitraum." // "Lỗi khi lấy dữ liệu Timeline lịch hẹn trong khoảng thời gian đã chọn"
    );

    public static readonly Error CustomerUpsertFailed = new(
        "Repo.Customer.UpsertFailed",
        "Fehler beim Upsert der bestehenden Customer Info.");

    public static readonly Error CustomerUpdateNoShowFailed = new(
        "Repo.Customer.UpdateNoShowFailed",
        "Fehler beim Update der bestehenden No Show Count des Customers.");
    
    public static readonly Error AppointmentInsertFailed = new(
        "Repo.Appointment.InsertFailed",
        "Ein unerwarteter Fehler ist beim Speichern des Termins aufgetreten." // Đã xảy ra lỗi không mong muốn khi lưu lịch hẹn.
    );

    // Lỗi khi bốc 1 lịch hẹn theo Id (rehydrate aggregate để đổi trạng thái / xếp lại giờ)
    public static readonly Error AppointmentFetchByIdFailed = new(
        "Repo.Appointment.FetchByIdFailed",
        "Fehler beim Laden des Termins." // Lỗi khi lấy lịch hẹn theo Id
    );

    // Lỗi khi cập nhật lịch hẹn (kéo-thả đổi thợ / xếp lại giờ)
    public static readonly Error AppointmentUpdateFailed = new(
        "Repo.Appointment.UpdateFailed",
        "Ein unerwarteter Fehler ist beim Aktualisieren des Termins aufgetreten." // Đã xảy ra lỗi không mong muốn khi cập nhật lịch hẹn.
    );

    // Lỗi khi bốc danh sách thợ thật (dựng cột Live Scheduler)
    public static readonly Error StaffFetchFailed = new(
        "Repo.Staff.FetchFailed",
        "Fehler beim Laden der Mitarbeiterliste." // "Lỗi khi lấy danh sách nhân viên"
    );
}

// Lỗi tầng Application/Service (điều phối nghiệp vụ, gác cổng đầu vào cho UI)
public static class ServiceErrors
{
    // Quét khoảng thời gian vượt trần cho phép -> chặn để bảo vệ hiệu năng DB (Performance Guard)
    public static readonly Error TimelineRangeTooLarge = new(
        "Service.Timeline.RangeTooLarge",
        "Der ausgewählte Zeitraum ist zu groß. Bitte wählen Sie einen kürzeren Zeitraum." // Khoảng thời gian chọn quá lớn. Vui lòng chọn khoảng ngắn hơn.
    );

    // Bọc lót lỗi khi tầng dưới (Repository) trả về thất bại lúc bốc dữ liệu Timeline
    public static readonly Error TimelineFetchFailed = new(
        "Service.Timeline.FetchFailed",
        "Die Termin-Timeline konnte nicht geladen werden. Bitte versuchen Sie es später erneut." // Không tải được Timeline lịch hẹn. Vui lòng thử lại sau.
    );

    // Bọc lót lỗi khi tầng dưới thất bại lúc bốc danh sách thợ (dựng cột Timeline)
    public static readonly Error StaffFetchFailed = new(
        "Service.Staff.FetchFailed",
        "Die Mitarbeiterliste konnte nicht geladen werden. Bitte versuchen Sie es später erneut." // Không tải được danh sách nhân viên. Vui lòng thử lại sau.
    );
}

public static class CustomerErrors
{
    // --- (FACTORY VALIDATION ERRORS) ---
    public static readonly Error CustomerNotFound = new(
        "Customer.NotFound",
        "Der Customers existiert nicht.");
    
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

public static class AppointmentErrors
{
    // --- (FACTORY & VALIDATION ERRORS) ---
    public static readonly Error InvalidServiceId = new(
        "Appointment.InvalidServiceId",
        "Die Service-ID ist ungültig oder fehlt." // ID dịch vụ không hợp lệ hoặc bị thiếu
    );

    public static readonly Error InvalidStartTime = new(
        "Appointment.InvalidStartTime",
        "Die Startzeit darf nicht in der Vergangenheit liegen." // Thời gian bắt đầu không được nằm trong quá khứ
    );

    public static readonly Error LeadTimeNotMet = new(
        "Appointment.LeadTimeNotMet",
        "Termine müssen mindestens 45 Minuten im Voraus gebucht werden." // Lịch hẹn phải được đặt trước ít nhất 45 phút (Lead Time nước Đức)
    );

    public static readonly Error InvalidTimeline = new(
        "Appointment.InvalidTimeline",
        "Die Zeitabschnitte des Termins sind ungültig. Die Reihenfolge der Phasen stimmt nicht." // Các giai đoạn thời gian không hợp lệ. Thứ tự các pha bị sai.
    );
    // --- (BUSINESS LOGIC ERRORS) ---

    // 422 Unprocessable: Slot giờ vừa bị người khác giật mất ở Bước 5
    public static readonly Error TimeSlotOccupied = new(
        "Appointment.TimeSlotOccupied",
        "Dieser Termin ist leider bereits vergeben." // Lịch hẹn này rất tiếc đã có người đặt mất rồi.
    );

    // --- LÝ DO CHẶN CỤ THỂ (map từ ValidationReason -> tooltip/toast nói rõ vì sao) ---

    // Kéo ca lùi về khung giờ đã trôi qua
    public static readonly Error SlotInPast = new(
        "Appointment.SlotInPast",
        "Diese Uhrzeit liegt bereits in der Vergangenheit." // Giờ này đã trôi qua rồi.
    );

    // Ca tràn qua giờ đóng cửa
    public static readonly Error SlotAfterClosingTime = new(
        "Appointment.SlotAfterClosingTime",
        "Der Termin überschreitet die Öffnungszeiten." // Ca vượt quá giờ đóng cửa.
    );

    // Per-staff (online): không còn thợ đúng năng lực nào rảnh trọn khối active tại slot này
    public static readonly Error NoCapableStaffFree = new(
        "Appointment.NoCapableStaffFree",
        "Kein passender Mitarbeiter ist zu dieser Zeit frei." // Không còn thợ hợp vai nào rảnh giờ này.
    );

    // Per-staff (admin targeted): thợ đích không đủ năng lực cho dịch vụ (VD kéo ca cắt lên thợ hóa chất)
    public static readonly Error StaffNotCapable = new(
        "Appointment.StaffNotCapable",
        "Dieser Mitarbeiter kann diese Dienstleistung nicht durchführen." // Thợ này không đảm nhận được dịch vụ này.
    );

    // Per-staff (admin targeted): thân thợ đích đã kẹt ca khác trong khối giờ này
    public static readonly Error StaffColumnBusy = new(
        "Appointment.StaffColumnBusy",
        "Dieser Mitarbeiter ist zu dieser Zeit bereits belegt." // Thợ này đang bận giờ này.
    );

    // 1 khách có 2 ca chồng giờ trong salon (Hard Constraint 03B)
    public static readonly Error CustomerDoubleBooked = new(
        "Appointment.CustomerDoubleBooked",
        "Dieser Kunde hat zu dieser Zeit bereits einen Termin." // Khách này đã có ca khác trùng giờ.
    );

    // 422 Unprocessable / Concurrency: Nghẽn mạch tranh chấp giây cuối (Npgsql 40001) tại Block Catch
    public static readonly Error ConcurrentCollision = new(
        "Appointment.ConcurrentCollision",
        "Ein temporärer Konflikt ist aufgetreten. Bitte versuchen Sie es noch einmal." // Có lỗi xung đột tạm thời xảy ra. Vui lòng thử lại!
    );

    // Bổ sung: Lỗi khi cố chuyển trạng thái bậy bạ (ví dụ lịch đã Done rồi mà còn đòi hủy)
    public static readonly Error InvalidStatusTransition = new(
        "Appointment.InvalidStatusTransition",
        "Der Status dieses Termins kann nicht geändert werden." // Không thể thay đổi trạng thái của lịch hẹn này.
    );

    // Bổ sung: Lỗi khi cố hủy một lịch hẹn đã hoàn thành hoặc đã bị hủy trước đó
    public static readonly Error CannotCancelFinishedAppointment = new(
        "Appointment.CannotCancelFinishedAppointment",
        "Ein bereits abgeschlossener oder stornierter Termin kann nicht mehr geändert werden." // Lịch hẹn đã hoàn thành hoặc đã hủy thì không thể thay đổi nữa.
    );

    // 500 Internal Server Error: Sập mạng DB hoặc chèn lịch thất bại ở Bước 7
    public static readonly Error InsertFailed = new(
        "Repo.Appointment.InsertFailed",
        "Ein unerwarteter Fehler ist aufgetreten." // Đã xảy ra lỗi không mong muốn hệ thống.
    );

    // 404 Not Found: Kéo-thả một ca không còn tồn tại (đã bị xóa/không đúng Id)
    public static readonly Error NotFound = new(
        "Appointment.NotFound",
        "Der Termin wurde nicht gefunden." // Không tìm thấy lịch hẹn.
    );

    /// <summary>
    /// Quy đổi <see cref="ValidationReason"/> (chân lý Engine) -> Error cụ thể để toast/tooltip nói RÕ vì sao.
    /// Các lý do xếp mềm (Golden Hour, phân mảnh) chỉ xảy ra ở bối cảnh khách online -> gộp về TimeSlotOccupied.
    /// </summary>
    public static Error FromReason(ValidationReason reason) => reason switch
    {
        ValidationReason.PastCutoff => SlotInPast,
        ValidationReason.AfterClosingTime => SlotAfterClosingTime,
        ValidationReason.NoCapableStaffFree => NoCapableStaffFree,
        ValidationReason.StaffNotCapable => StaffNotCapable,
        ValidationReason.StaffColumnBusy => StaffColumnBusy,
        ValidationReason.CustomerDoubleBooked => CustomerDoubleBooked,
        _ => TimeSlotOccupied
    };
}

public static class StaffErrors
{
    // --- (VALIDATION & BUSINESS ERRORS) ---
    
    // Lỗi khi cố tình truyền vào một Guid trống (Guid.Empty) để gán cho thợ thật
    public static readonly Error InvalidStaffId = new(
        "Staff.InvalidStaffId",
        "Die Mitarbeiter-ID ist ungültig oder fehlt." // ID nhân viên không hợp lệ hoặc bị thiếu
    );

    // Thêm sẵn lỗi phòng thủ nếu thợ đó đã nghỉ việc hoặc không còn hoạt động (IsActive = False)
    public static readonly Error StaffNotActive = new(
        "Staff.StaffNotActive",
        "Dieser Mitarbeiter ist zurzeit nicht aktiv und kann keine Termine khách übernehmen." // Nhân viên này hiện không hoạt động và không thể nhận lịch hẹn.
    );
}
