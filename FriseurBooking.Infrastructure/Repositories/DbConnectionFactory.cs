using System.Data;
using System.Data.Common;
using FriseurBooking.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace FriseurBooking.Infrastructure.Repositories;

public class DbConnectionFactory(IConfiguration configuration) : IDbConnectionFactory
{
    private readonly string _connectionString = configuration.GetConnectionString("PostgresConnection")
                                                ?? throw new ArgumentException(
                                                    nameof(configuration),
                                                    "Chưa cấu hình chuỗi PostgresConnection trong appsettings.json");

    public async Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}