using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Domain.Interfaces;

public interface IHairServiceRepository
{
    Task<Result<IReadOnlyList<HairService>>> GetAllAsync();
}