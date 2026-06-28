using FriseurBooking.Application.DTOs;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Interfaces;

public interface IPublicCatalogService
{
    Task<Result<IReadOnlyList<PublicServiceDto>>> GetAvailableServicesAsync();
}