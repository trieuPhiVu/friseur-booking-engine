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

    public async Task<Result<IReadOnlyList<WalkinPresetDto>>> GetWalkinPresetsAsync(int take = 8)
    {
        var repoResult = await hairRepository.GetAllAsync();
        if (repoResult.IsFailure)
        {
            return Result<IReadOnlyList<WalkinPresetDto>>.Failure(repoResult.ErrorInfo);
        }

        var services = repoResult.Value ?? [];

        // take <= 0 -> rỗng (chặn đầu vào rác). GetAllAsync đã ORDER BY sortorder ASC nên Take = Top-N
        // đúng thứ tự anh chủ đã sắp — không cần sort lại ở đây.
        var presets = services
            .Take(Math.Max(0, take))
            .Select(s => new WalkinPresetDto(
                s.Id,
                s.Name,
                s.ServiceMinutes,
                s.WaitingMinutes,
                s.StylingMinutes,
                s.BufferMinutes,
                s.IsChemical,
                s.IsCutting,
                s.DisplayPrice))
            .ToList();

        return Result<IReadOnlyList<WalkinPresetDto>>.Success(presets);
    }
}