using FriseurBooking.Application.DTOs;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Application.Services;

public class PublicCatalogService(IHairServiceRepository hairRepository) : IPublicCatalogService
{
    public async Task<Result<IReadOnlyList<PublicServiceDto>>> GetAvailableServicesAsync()
    {
        var repoResult = await hairRepository.GetAllAsync();
        if (repoResult.IsFailure)
        {
            return Result<IReadOnlyList<PublicServiceDto>>.Failure(repoResult.ErrorInfo);
        }

        if (repoResult.Value == null || repoResult.Value.Count == 0)
        {
            return Result<IReadOnlyList<PublicServiceDto>>.Success([]);
        }
        var publicServiceDtos = repoResult.Value
            .Select(s => new PublicServiceDto
            {
                Id = s.Id,
                CategoryName = s.CategoryName,
                Name = s.Name,
                HairLength = s.HairLength,
                DisplayPrice = s.DisplayPrice,
                // Tính tổng thời gian thực tế khách phải ngồi tại tiệm
                TotalDurationMinutes = s.ServiceMinutes + s.WaitingMinutes + s.StylingMinutes + s.BufferMinutes
            })
            .ToList();
        return Result<IReadOnlyList<PublicServiceDto>>.Success(publicServiceDtos.AsReadOnly());
    }
}