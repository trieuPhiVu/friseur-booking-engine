using System.Data;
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

    public async Task<IDbConnection> CreateConnectionAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }
}