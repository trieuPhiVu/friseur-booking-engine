using System.Data;
using System.Data.Common;

namespace FriseurBooking.Application.Common.Interfaces;

public interface IDbConnectionFactory
{
    /// <summary>
    /// Khởi tạo, mở sẵn kết nối và trả về một instance IDbConnection sạch để xài Dapper
    /// </summary>
    Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default);
}