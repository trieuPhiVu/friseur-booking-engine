using System.Data;
using Dapper;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Npgsql;

namespace FriseurBooking.Infrastructure.Repositories;

public class HairServiceRepository : IHairServiceRepository
{
    private readonly string _connectionString;

    public HairServiceRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<Result<IReadOnlyList<HairService>>> GetAllAsync()
    {
        const string sql = @"
                            SELECT Id, CategoryName, Name, HairLength, 
                                   ServiceMinutes, WaitingMinutes, StylingMinutes, BufferMinutes, 
                                   MaxParallelSlots, DisplayPrice, SortOrder, IsChemical
                            FROM Services 
                            ORDER BY 
                                -- 1. Ưu tiên hàng đầu: Sắp xếp theo nhóm danh mục do anh Hưng cấu hình
                                SortOrder ASC, 
                                -- 2. Ưu tiên 2: Gom các dịch vụ cùng tên lại với nhau
                                Name ASC, 
                                -- 3. Ưu tiên 3: Ép mốc thời gian/độ dài tóc hiển thị chuẩn quy ước tiệm tóc Đức
                                CASE HairLength
                                    WHEN 'All'    THEN 1
                                    WHEN 'Kurz'   THEN 2
                                    WHEN 'Mittel' THEN 3
                                    WHEN 'Lang'   THEN 4
                                    ELSE 5 
                                END ASC;";
        try
        {
            using IDbConnection connection = new NpgsqlConnection(_connectionString);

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

    public async Task<Result<ServiceTimeConfig?>> GetServiceTimeConfigAsync(Guid serviceId)
    {
        const string sql = @"
            SELECT 
                serviceminutes, 
                waitingminutes, 
                stylingminutes, 
                bufferminutes,
                maxparallelslots,
                ischemical
            FROM services 
            WHERE id = @ServiceId;";
        try
        {
            using IDbConnection connection = new NpgsqlConnection(_connectionString);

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

    public async Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date)
    {
        // Tối ưu Index Scan: Chuyển DateOnly thành khoảng Start/End của ngày để tận dụng Index TIMESTAMPTZ
        var startOfDay = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endOfDay = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        // REFACTOR: INNER JOIN qua bảng services để bốc trúng cột ischemical của ca cũ đó lên
        const string sql = @"
                        SELECT 
                            a.starttime AS StartTime, 
                            a.serviceend AS ServiceEnd, 
                            a.waitingend AS WaitingEnd, 
                            a.endtime AS EndTime,
                            s.ischemical AS IsChemical
                        FROM appointments a
                        INNER JOIN services s ON a.serviceid = s.id
                        WHERE a.starttime >= @StartOfDay 
                          AND a.starttime <= @EndOfDay 
                          AND a.status = 'Confirmed';";
        try
        {
            using IDbConnection connection = new NpgsqlConnection(_connectionString);
            var result =
                await connection.QueryAsync<AppointmentTimeData>(sql,
                    new { StartOfDay = startOfDay, EndOfDay = endOfDay });

            return Result<IReadOnlyList<AppointmentTimeData>>.Success(result.ToList().AsReadOnly());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<AppointmentTimeData>>.Failure(
                $"{RepoErrors.ExistingAppointmentsFetchFailed.Description} | Details: {ex.Message}",
                RepoErrors.ExistingAppointmentsFetchFailed);
        }
    }
}