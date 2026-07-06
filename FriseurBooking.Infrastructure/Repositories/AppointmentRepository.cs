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

public class AppointmentRepository(IDbConnectionFactory connectionFactory) : IAppointmentRepository
{
    public async Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date, CancellationToken cancellationToken)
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
                            s.ischemical AS IsChemical,
                            s.iscutting AS IsCutting
                        FROM appointments a
                        INNER JOIN services s ON a.serviceid = s.id
                        WHERE a.starttime >= @StartOfDay 
                          AND a.starttime <= @EndOfDay 
                          AND a.status = 'Confirmed';";
        try
        {
            await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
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

    public async Task<Result<Guid>> InsertAppointmentAsync(Appointment appointment, IDbTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = @"
            INSERT INTO appointments (
            id, customerid, serviceid, staffid, token, 
            starttime, serviceend, waitingend, endtime, 
            priceatbooking, status, iswalkin, notesfromcustomer, createdat
            )   
            VALUES (
            @Id, @CustomerId, @ServiceId, @StaffId, @Token, 
            @StartTime, @ServiceEnd, @WaitingEnd, @EndTime, 
            @PriceAtBooking, @Status, @IsWalkIn, @NotesFromCustomer, @CreatedAt
            )
            RETURNING id;";
        try
        {
            // Trích xuất IDbConnection từ con Transaction được tầng Application cấp phát sang
            var connection = transaction.Connection;
            if (connection is null)
            {
                return Result<Guid>.Failure(
                    $"{RepoErrors.AppointmentInsertFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                    RepoErrors.AppointmentInsertFailed);
            }

            // Thực thi lệnh cắm giắc xuống đĩa cứng vật lý bằng Dapper
            var insertedId = await connection.ExecuteScalarAsync<Guid>(
                sql, 
                new {
                    appointment.Id,
                    appointment.CustomerId,
                    appointment.ServiceId,
                    appointment.StaffId,
                    appointment.Token,
                    // Đảm bảo ép chặt kiểu dữ liệu múi giờ trước khi nện xuống cột TIMESTAMPTZ
                    StartTime = appointment.StartTime.ToUniversalTime(),
                    ServiceEnd = appointment.ServiceEnd.ToUniversalTime(),
                    WaitingEnd = appointment.WaitingEnd.ToUniversalTime(),
                    EndTime = appointment.EndTime.ToUniversalTime(),
                    appointment.PriceAtBooking,
                    appointment.Status,
                    appointment.IsWalkIn,
                    appointment.NotesFromCustomer,
                    CreatedAt = appointment.CreatedAt.ToUniversalTime()
                }, 
                transaction);

            // Thành công mỹ mãn, trả về con ID để UI bốc lên hiển thị cho khách Đức
            return Result<Guid>.Success(insertedId);
        }
        catch (NpgsqlException ex) when (ex.SqlState == "40001") 
        {
            return Result<Guid>.Failure(AppointmentErrors.ConcurrentCollision); 
        }
        catch (Exception ex)
        {
            // Phòng thủ hạ tầng: Bắt trọn gói các lỗi sập mạng, gãy kết nối, nổ Constraint và đóng gói an toàn
            return Result<Guid>.Failure(
                $"{RepoErrors.AppointmentInsertFailed.Description} | Details: {ex.Message}",
                RepoErrors.AppointmentInsertFailed);
        }
    }
}