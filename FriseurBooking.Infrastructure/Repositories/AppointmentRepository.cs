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
    public async Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date,
        CancellationToken cancellationToken)
    {
        var berlinZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        // 1. CHUẨN HÓA KHOẢNG QUÉT INDEX: Tính chính xác mốc mùng 1 đầu ngày và cuối ngày Đức sang giờ UTC
        var localStart = date.ToDateTime(TimeOnly.MinValue); // 08/07/2026 00:00:00 (Chưa chỉ định múi giờ)
        var localEnd = date.ToDateTime(TimeOnly.MaxValue); // 08/07/2026 23:59:59

        // Chuyển khoảng thời gian vật lý của Đức về đúng mốc UTC để Postgres quét Index cực nhanh
        var startOfDayUtc =
            TimeZoneInfo.ConvertTimeToUtc(localStart, berlinZone); // Ví dụ: lùi 2 tiếng thành 22:00 ngày hôm trước
        var endOfDayUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, berlinZone);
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
            // Truy vấn dữ liệu thô (Dapper sẽ bốc các mốc giờ UTC gốc từ DB lên, ví dụ: 08:30 UTC)
            var rawResult = await connection.QueryAsync<AppointmentTimeData>(sql,
                new { StartOfDay = startOfDayUtc, EndOfDay = endOfDayUtc });
            // 2. CHUYỂN ĐỔI MÚI GIỜ TRÊN RAM: Ép tất cả các mốc UTC từ DB quay ngược về đúng giờ hiển thị tại Berlin
            var processedResult = rawResult.Select(a => new AppointmentTimeData
            (
                // Ép từ 08:30 UTC trở lại thành 10:30 Berlin đúng thực tế nước Đức
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.StartTime, DateTimeKind.Utc),
                    berlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.ServiceEnd, DateTimeKind.Utc), berlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.WaitingEnd, DateTimeKind.Utc), berlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.EndTime, DateTimeKind.Utc), berlinZone),
                a.IsChemical,
                a.IsCutting
            )).ToList().AsReadOnly();

            return Result<IReadOnlyList<AppointmentTimeData>>.Success(processedResult);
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
                new
                {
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