namespace FriseurBooking.Domain.Entities.DTOs;

public record AppointmentTimeData(
    DateTime StartTime,
    DateTime ServiceEnd,
    DateTime WaitingEnd,
    DateTime EndTime,
    bool IsChemical,
    bool IsCutting
);