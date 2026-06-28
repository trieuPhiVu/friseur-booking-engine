using System.Data;
using Dapper;
using FriseurBooking.Domain.Entities;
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
        const string sql = $@"
                            SELECT Id, CategoryName, Name, HairLength, 
                                   ServiceMinutes, WaitingMinutes, StylingMinutes, BufferMinutes, 
                                   MaxParallelSlots, DisplayPrice, SortOrder 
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
}