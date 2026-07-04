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
    
    private Appointment(
        Guid id, Guid customerId, Guid serviceId, Guid staffId, string token,
        DateTime startTime, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        string priceAtBooking, string status, bool isWalkIn, string? notesFromCustomer)
    {
        Id = id;
        CustomerId = customerId;
        ServiceId = serviceId;
        StaffId = staffId;
        Token = token;
        StartTime = startTime;
        ServiceEnd = serviceEnd;
        WaitingEnd = waitingEnd;
        EndTime = endTime;
        PriceAtBooking = priceAtBooking;
        Status = status;
        IsWalkIn = isWalkIn;
        NotesFromCustomer = notesFromCustomer;
        CreatedAt = DateTime.UtcNow;
    }
    
    // --- [FACTORY METHOD - ĐẶT LỊCH VÃNG LAI] ---
    public static Result<Appointment> CreateNew(
        Guid customerId,
        Guid serviceId,
        Guid staffId,
        DateTime startTime,
        DateTime serviceEnd,
        DateTime waitingEnd,
        DateTime endTime,
        string priceAtBooking,
        string? notesFromCustomer)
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
            startTime: startTime.ToUniversalTime(),
            serviceEnd: serviceEnd.ToUniversalTime(),
            waitingEnd: waitingEnd.ToUniversalTime(),
            endTime: endTime.ToUniversalTime(),
            priceAtBooking: priceAtBooking,
            status: "Confirmed", 
            isWalkIn: false,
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

    // Chủ tiệm điều phối thợ khác sang gánh thay thợ ảo
    public Result AssignStaff(Guid newStaffId)
    {
        if (newStaffId == Guid.Empty)
            return Result.Failure(StaffErrors.InvalidStaffId);

        StaffId = newStaffId;
        return Result.Success();
    }
}