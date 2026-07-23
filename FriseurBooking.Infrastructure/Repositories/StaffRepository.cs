using Dapper;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

namespace FriseurBooking.Infrastructure.Repositories;

// Primary Constructor: mượn nhà máy kết nối chung (Singleton) để mở connection Dapper sạch mỗi lần đọc.
public class StaffRepository(IDbConnectionFactory connectionFactory) : IStaffRepository
{
    // Thợ ảo "Warteliste" (Sảnh chờ) mang id toàn số 0 -> KHÔNG phải cột thợ, loại thẳng tại query.
    private static readonly Guid WartelisteStaffId = Guid.Empty;

    public async Task<Result<IReadOnlyList<StaffDto>>> GetActiveStaffAsync(CancellationToken cancellationToken)
    {
        // Cột viết thường theo chuẩn Postgres, alias PascalCase khớp property (Dapper match case-insensitive).
        // Chỉ lấy thợ đang hoạt động, bỏ Sảnh chờ; xếp theo tên để cột Timeline luôn ổn định thứ tự.
        const string sql = @"
            SELECT
                id         AS Id,
                name       AS Name,
                title      AS Title,
                iscutting  AS IsCutting,
                ischemical AS IsChemical
            FROM staffs
            WHERE isactive = TRUE
              AND id <> @WartelisteId
            ORDER BY name ASC;";
        try
        {
            await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);

            // CommandDefinition để đẩy CancellationToken xuống tận Npgsql, hủy query khi client ngắt kết nối.
            var command = new CommandDefinition(
                sql,
                new { WartelisteId = WartelisteStaffId },
                cancellationToken: cancellationToken);

            var staff = (await connection.QueryAsync<StaffDto>(command)).ToList();

            return Result<IReadOnlyList<StaffDto>>.Success(staff);
        }
        catch (Exception ex)
        {
            // Phòng thủ hạ tầng: gói mọi lỗi sập mạng/gãy kết nối/nổ query vào Result chuẩn hệ thống.
            return Result<IReadOnlyList<StaffDto>>.Failure(
                $"{RepoErrors.StaffFetchFailed.Description} | Details: {ex.Message}",
                RepoErrors.StaffFetchFailed);
        }
    }
}
