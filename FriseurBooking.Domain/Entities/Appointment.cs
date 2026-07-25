using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Entities;

public class Appointment
{
    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid ServiceId { get; private set; }
    public Guid StaffId { get; private set; }
    public string Token { get; private set; }
    public DateTime StartTime { get; private set; }
    public DateTime ServiceEnd { get; private set; }
    public DateTime WaitingEnd { get; private set; }
    public DateTime EndTime { get; private set; }
    public string PriceAtBooking { get; private set; }
    public string Status { get; private set; }
    public bool IsWalkIn { get; private set; }
    public string? NotesFromCustomer { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // Ctor cho ca mới: uỷ thác xuống ctor lõi, dập mốc tạo = UtcNow
    private Appointment(
        Guid id, Guid customerId, Guid serviceId, Guid staffId, string token,
        DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        string priceAtBooking, string status, bool isWalkIn, string? notesFromCustomer)
        : this(id, customerId, serviceId, staffId, token,
            startTime, serviceEnd, waitingEnd, endTime,
            priceAtBooking, status, isWalkIn, notesFromCustomer, DateTime.UtcNow)
    {
    }

    // Ctor lõi: chuẩn hóa 4 mốc 3-Phase về UTC tròn phút, nhận CreatedAt để dùng chung cho ca mới lẫn Restore
    private Appointment(
        Guid id, Guid customerId, Guid serviceId, Guid staffId, string token,
        DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        string priceAtBooking, string status, bool isWalkIn, string? notesFromCustomer, DateTime createdAt)
    {
        Id = id;
        CustomerId = customerId;
        ServiceId = serviceId;
        StaffId = staffId;
        Token = token;
        StartTime = EnsureNormalizedUtc(startTime);
        ServiceEnd = EnsureNormalizedUtc(serviceEnd);
        WaitingEnd = EnsureNormalizedUtc(waitingEnd);
        EndTime = EnsureNormalizedUtc(endTime);
        PriceAtBooking = priceAtBooking;
        Status = status;
        IsWalkIn = isWalkIn;
        NotesFromCustomer = notesFromCustomer;
        CreatedAt = createdAt;
    }

    // --- [FACTORY METHOD - ĐẶT LỊCH ONLINE/ĐIỆN THOẠI] ---
    public static Result<Appointment> CreateNew(
        Guid customerId,
        Guid serviceId,
        Guid staffId,
        DateTime startTime,
        DateTime serviceEnd,
        DateTime waitingEnd,
        DateTime endTime,
        string priceAtBooking,
        string? notesFromCustomer) =>
        CreateInternal(customerId, serviceId, staffId, startTime, serviceEnd, waitingEnd, endTime,
            priceAtBooking, notesFromCustomer, isWalkIn: false);

    // --- [FACTORY METHOD - ĐẶT LỊCH VÃNG LAI 1-CHẠM TẠI QUẦY (Ticket 10E)] ---
    // Y hệt CreateNew nhưng bật cờ isWalkIn -> Repo ghi bookingsource='WalkIn' + badge "Walk-in" amber.
    // Vẫn gác cổng invariant timeline giống ca online (không nới lỏng bất biến dữ liệu).
    public static Result<Appointment> CreateWalkIn(
        Guid customerId,
        Guid serviceId,
        Guid staffId,
        DateTime startTime,
        DateTime serviceEnd,
        DateTime waitingEnd,
        DateTime endTime,
        string priceAtBooking,
        string? notesFromCustomer) =>
        CreateInternal(customerId, serviceId, staffId, startTime, serviceEnd, waitingEnd, endTime,
            priceAtBooking, notesFromCustomer, isWalkIn: true);

    // Lõi dùng chung cho CreateNew (online) và CreateWalkIn (vãng lai): chỉ khác đúng cờ isWalkIn.
    private static Result<Appointment> CreateInternal(
        Guid customerId, Guid serviceId, Guid staffId,
        DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        string priceAtBooking, string? notesFromCustomer, bool isWalkIn)
    {
        // 1. Gác cổng dải băng thời gian y chang CONSTRAINT dưới DB
        if (startTime >= serviceEnd || serviceEnd > waitingEnd || waitingEnd > endTime)
        {
            return Result<Appointment>.Failure(AppointmentErrors.InvalidTimeline);
        }

        // 2. Tự động nặn Token bảo mật (Dùng để gửi link hủy lịch qua WhatsApp/Email sau này)
        string secureToken = Convert.ToBase64String(Guid.NewGuid().ToByteArray())
            .Replace("/", "")
            .Replace("+", "")
            .Replace("=", ""); // Chuỗi ra sạch sẽ ~22 ký tự, KHÔNG dùng Substring nữa.

        var appointment = new Appointment(
            id: Guid.NewGuid(),
            customerId: customerId,
            serviceId: serviceId,
            staffId: staffId,
            token: secureToken,
            // Ctor lõi tự chuẩn hóa 4 mốc về UTC tròn phút (EnsureNormalizedUtc)
            startTime: startTime,
            serviceEnd: serviceEnd,
            waitingEnd: waitingEnd,
            endTime: endTime,
            priceAtBooking: priceAtBooking,
            status: "Confirmed",
            isWalkIn: isWalkIn,
            notesFromCustomer: notesFromCustomer
        );

        return Result<Appointment>.Success(appointment);
    }
    // --- [BEHAVIORS - CÁC HÀNH VI ĐỔI TRẠNG THÁI] ---

    // Khách bùng lịch
    public Result MarkAsNoShow()
    {
        if (Status != "Confirmed")
            return Result.Failure(AppointmentErrors.InvalidStatusTransition);

        Status = "NoShow";
        return Result.Success();
    }

    // Hủy lịch hẹn
    public Result Cancel()
    {
        if (Status == "Done" || Status == "Cancelled")
            return Result.Failure(AppointmentErrors.CannotCancelFinishedAppointment);

        Status = "Cancelled";
        return Result.Success();
    }

    // Hoàn thành ca hẹn (Mới bổ sung cho ticket 05A)
    public Result MarkAsDone()
    {
        if(Status != "Confirmed")
            return Result.Failure(AppointmentErrors.InvalidStatusTransition);
        
        Status = "Done";
        return Result.Success();
    }
    // Chủ tiệm điều phối thợ khác sang gánh thay thợ ảo
    public Result AssignStaff(Guid newStaffId)
    {
        // Chỉ ca đang 'Confirmed' mới được đổi thợ; ca đã Cancelled/NoShow/Done thì khóa cứng
        if (Status != "Confirmed")
            return Result.Failure(AppointmentErrors.InvalidStatusTransition);

        if (newStaffId == Guid.Empty)
            return Result.Failure(StaffErrors.InvalidStaffId);

        StaffId = newStaffId;
        return Result.Success();
    }

    // --- [KÉO-THẢ: XẾP LẠI LỊCH TRÊN LIVE SCHEDULER] ---

    // Overload tịnh tiến: dời cả ca 3-Phase sang mốc bắt đầu mới, GIỮ NGUYÊN độ dài từng pha gốc.
    // Dùng khi kéo-thả nguyên khối ca sang khung giờ khác mà không đổi dịch vụ.
    public Result Reschedule(DateTime newStartTime)
    {
        var newStart = EnsureNormalizedUtc(newStartTime);

        // Đo độ dài gốc của từng pha (Service / Waiting / Styling) để dịch nguyên khối
        var serviceDuration = ServiceEnd - StartTime;
        var waitingDuration = WaitingEnd - ServiceEnd;
        var stylingDuration = EndTime - WaitingEnd;

        var newServiceEnd = newStart + serviceDuration;
        var newWaitingEnd = newServiceEnd + waitingDuration;
        var newEndTime = newWaitingEnd + stylingDuration;

        // Tái sử dụng logic gác cổng ở overload đầy đủ bên dưới
        return Reschedule(newStart, newServiceEnd, newWaitingEnd, newEndTime);
    }

    // Overload đầy đủ: nhận 4 mốc đã tính sẵn, chuẩn hóa UTC tròn phút rồi gác cổng invariants trước khi ghi.
    public Result Reschedule(DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime)
    {
        if (Status != "Confirmed")
            return Result.Failure(AppointmentErrors.InvalidStatusTransition);

        var start = EnsureNormalizedUtc(startTime);
        var svcEnd = EnsureNormalizedUtc(serviceEnd);
        var waitEnd = EnsureNormalizedUtc(waitingEnd);
        var end = EnsureNormalizedUtc(endTime);

        // Gác cổng dải băng thời gian y chang CONSTRAINT dưới DB và factory CreateNew
        if (start >= svcEnd || svcEnd > waitEnd || waitEnd > end)
            return Result.Failure(AppointmentErrors.InvalidTimeline);

        StartTime = start;
        ServiceEnd = svcEnd;
        WaitingEnd = waitEnd;
        EndTime = end;
        return Result.Success();
    }

    // --- [REHYDRATION - DỰNG LẠI AGGREGATE TỪ DB] ---
    // Tái tạo nguyên trạng (giữ Id/Token/CreatedAt gốc), KHÔNG nặn Id/Token mới như CreateNew.
    // Chỉ Repository dùng khi bốc 1 lịch lên để đổi trạng thái/xếp lại giờ.
    public static Appointment Restore(
        Guid id, Guid customerId, Guid serviceId, Guid staffId, string token,
        DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        string priceAtBooking, string status, bool isWalkIn, string? notesFromCustomer, DateTime createdAt) =>
        new(id, customerId, serviceId, staffId, token,
            startTime, serviceEnd, waitingEnd, endTime,
            priceAtBooking, status, isWalkIn, notesFromCustomer, createdAt);

    // --- [PRIVATE HELPER] ---
    // Chuẩn hóa mốc thời gian về UTC tròn phút (gọt sạch giây + mili-giây) trước khi lưu TIMESTAMPTZ
    // hoặc cộng trừ TimeSpan, tránh sai số dải lẻ khiến gác cổng timeline giáp ranh bị lọt lưới.
    private static DateTime EnsureNormalizedUtc(DateTime dt)
    {
        var utc = dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc) // Unspecified: đóng nhãn Utc, không xê dịch giờ theo server
        };

        return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, DateTimeKind.Utc);
    }
}