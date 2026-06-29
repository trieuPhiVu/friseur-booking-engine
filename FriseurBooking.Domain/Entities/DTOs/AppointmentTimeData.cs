namespace FriseurBooking.Domain.Entities.DTOs;

public abstract record AppointmentTimeData(
    DateTime StartTime,
    DateTime ServiceEnd,
    DateTime WaitingEnd,
    DateTime EndTime,
    bool IsChemical
);