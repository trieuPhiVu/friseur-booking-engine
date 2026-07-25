using System.Data;
using System.Data.Common;
using Dapper;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Npgsql;

namespace FriseurBooking.Infrastructure.Repositories;

public class CustomerRepository(IDbConnectionFactory connectionFactory) : ICustomerRepository
{
    public async Task<Result<Guid>> UpsertCustomerAsync(Customer customer, DbTransaction transaction, CancellationToken cancellationToken)
    {
        const string sql = @"INSERT INTO customers (id, fullname, phone, email, noshowcount, createdat)
                             VALUES (@id, @fullname, @phone, @email, @noshowcount, @createdat)
                             ON CONFLICT (phone)
                             DO UPDATE SET
                                fullname = EXCLUDED.fullname,                                
                                email = COALESCE(EXCLUDED.email, customers.email)
                             RETURNING id;";
        try
        {
            var connection = transaction?.Connection;

            // Nếu nó bị null (hoặc không có transaction), lúc này mới mở kết nối mới bằng Async
            if (connection is null)
            {
                connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
            }
            var customerId = await connection.ExecuteScalarAsync<Guid>(sql, customer, transaction);
            return Result<Guid>.Success(customerId);
        }
        catch (Exception ex)
        {
            return Result<Guid>.Failure(
                $"{RepoErrors.CustomerUpsertFailed.Description} | Details: {ex.Message}",
                RepoErrors.CustomerUpsertFailed);
        }
    }

    public async Task<Result> IncrementNoShowAsync(Guid customerId, IDbTransaction transaction, CancellationToken cancellationToken = default)
    {
        const string sql = @"
        UPDATE customers
        SET noshowcount = noshowcount + 1
        WHERE id = @CustomerId;";

        try
        {
            // Trích xuất IDbConnection từ con Transaction được tầng Application cấp phát sang
            var connection = transaction.Connection;
            if (connection is null)
            {
                return Result.Failure(
                    $"{RepoErrors.CustomerUpdateNoShowFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                    RepoErrors.CustomerUpdateNoShowFailed);
            }

            var affectedRows = await connection.ExecuteAsync(
                new CommandDefinition(
                    sql,
                    new { CustomerId = customerId },
                    transaction,
                    cancellationToken: cancellationToken));

            // Không dòng nào bị đụng -> khách không tồn tại
            if (affectedRows == 0)
            {
                return Result.Failure(CustomerErrors.CustomerNotFound);
            }

            return Result.Success();
        }
        catch (NpgsqlException ex) when (ex.SqlState == "40001")
        {
            // Tranh chấp Serializable
            return Result.Failure(AppointmentErrors.ConcurrentCollision);
        }
        catch (Exception ex)
        {
            return Result.Failure(
                $"{RepoErrors.CustomerUpdateNoShowFailed.Description} | Details: {ex.Message}",
                RepoErrors.CustomerUpdateNoShowFailed);
        }
    }
}