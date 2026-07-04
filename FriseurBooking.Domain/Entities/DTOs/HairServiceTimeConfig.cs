namespace FriseurBooking.Domain.Entities.DTOs;

// --- DTOs TINH GỌN CHỈ PHỤC VỤ TRUY VẤN AVAILABLE-SLOTS (NÉ SELECT *) ---
public record ServiceTimeConfig(
    int ServiceMinutes, 
    int WaitingMinutes, 
    int StylingMinutes, 
    int BufferMinutes,
    int MaxParallelSlots,
    bool IsChemical,
    bool IsCutting,
    string DisplayPrice
);