using System.Data;
using Dapper;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Npgsql;

namespace FriseurBooking.Infrastructure.Repositories;

public class HairServiceRepository(IDbConnectionFactory connectionFactory) : IHairServiceRepository
{
    public async Task<Result<IReadOnlyList<HairService>>> GetAllAsync()
    {
        const string sql = @"
                            SELECT id, categoryname, name, hairlength, 
       serviceminutes, waitingminutes, stylingminutes, bufferminutes, 
       maxparallelslots, displayprice, sortorder, ischemical, iscutting
FROM services 
ORDER BY 
    sortorder ASC, 
    name ASC, 
    CASE hairlength
        WHEN 'All'    THEN 1
        WHEN 'Kurz'   THEN 2
        WHEN 'Mittel' THEN 3
        WHEN 'Lang'   THEN 4
        ELSE 5 
    END ASC;";
        try
        {
            using var connection = await connectionFactory.CreateConnectionAsync();

            var hairService = (await connection.QueryAsync<HairService>(sql)).ToList();

            return Result<IReadOnlyList<HairService>>.Success(hairService);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<HairService>>.Failure(
                RepoErrors.QueryServicesError.Description + ex.Message,
                RepoErrors.QueryServicesError
            );
        }
    }

    public async Task<Result<ServiceTimeConfig?>> GetServiceTimeConfigAsync(Guid serviceId,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT 
                serviceminutes, 
                waitingminutes, 
                stylingminutes, 
                bufferminutes,
                maxparallelslots,
                ischemical,
                iscutting,
                displayprice
            FROM services 
            WHERE id = @ServiceId;";
        try
        {
            using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);

            var serviceTimeConfig =
                (await connection.QuerySingleOrDefaultAsync<ServiceTimeConfig>(sql, new { ServiceId = serviceId }));

            return Result<ServiceTimeConfig?>.Success(serviceTimeConfig);
        }
        catch (Exception ex)
        {
            return Result<ServiceTimeConfig?>.Failure(
                $"{RepoErrors.ServiceTimeConfigFetchFailed.Description} | Details: {ex.Message}",
                RepoErrors.ServiceTimeConfigFetchFailed);
        }
    }
}