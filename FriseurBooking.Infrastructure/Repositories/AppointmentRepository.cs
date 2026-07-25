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
    // Múi giờ vận hành nghiệp vụ (Europe/Berlin). Cache 1 lần dùng chung cho mọi query,
    // tránh gọi FindSystemTimeZoneById lặp lại mỗi lần đọc lịch.
    private static readonly TimeZoneInfo BerlinZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public async Task<Result<IReadOnlyList<AppointmentTimeData>>> GetExistingAppointmentsAsync(DateOnly date,
        Guid? excludeAppointmentId, CancellationToken cancellationToken)
    {
        // 1. CHUẨN HÓA KHOẢNG QUÉT INDEX: Tính chính xác mốc mùng 1 đầu ngày và cuối ngày Đức sang giờ UTC
        var localStart = date.ToDateTime(TimeOnly.MinValue); // 08/07/2026 00:00:00 (Chưa chỉ định múi giờ)
        var localEnd = date.ToDateTime(TimeOnly.MaxValue); // 08/07/2026 23:59:59

        // Chuyển khoảng thời gian vật lý của Đức về đúng mốc UTC để Postgres quét Index cực nhanh
        var startOfDayUtc =
            TimeZoneInfo.ConvertTimeToUtc(localStart, BerlinZone); // Ví dụ: lùi 2 tiếng thành 22:00 ngày hôm trước
        var endOfDayUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, BerlinZone);

        // REFACTOR: INNER JOIN qua bảng services để bốc trúng cột ischemical của ca cũ đó lên.
        // Kéo-thả: nếu có excludeAppointmentId thì loại chính ca đang kéo khỏi timeline (chống tự-va-chạm).
        string sql = @"
                        SELECT
                            a.starttime AS StartTime,
                            a.serviceend AS ServiceEnd,
                            a.waitingend AS WaitingEnd,
                            a.endtime AS EndTime,
                            s.ischemical AS IsChemical,
                            s.iscutting AS IsCutting,
                            a.staffid AS StaffId
                        FROM appointments a
                        INNER JOIN services s ON a.serviceid = s.id
                        WHERE a.starttime >= @StartOfDay
                          AND a.starttime <= @EndOfDay
                          AND a.status = 'Confirmed'";
        if (excludeAppointmentId.HasValue)
        {
            sql += " AND a.id <> @ExcludeId";
        }

        sql += ";";
        try
        {
            await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
            // Truy vấn dữ liệu thô (Dapper sẽ bốc các mốc giờ UTC gốc từ DB lên, ví dụ: 08:30 UTC)
            var rawResult = await connection.QueryAsync<AppointmentTimeData>(sql,
                new { StartOfDay = startOfDayUtc, EndOfDay = endOfDayUtc, ExcludeId = excludeAppointmentId });
            // 2. CHUYỂN ĐỔI MÚI GIỜ TRÊN RAM: Ép tất cả các mốc UTC từ DB quay ngược về đúng giờ hiển thị tại Berlin
            var processedResult = rawResult.Select(a => new AppointmentTimeData
            (
                // Ép từ 08:30 UTC trở lại thành 10:30 Berlin đúng thực tế nước Đức
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.StartTime, DateTimeKind.Utc),
                    BerlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.ServiceEnd, DateTimeKind.Utc), BerlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.WaitingEnd, DateTimeKind.Utc), BerlinZone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.EndTime, DateTimeKind.Utc), BerlinZone),
                a.IsChemical,
                a.IsCutting,
                a.StaffId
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

    public async Task<Result<IReadOnlyList<AppointmentTimelineDto>>> GetTimelineAppointmentsAsync(
        DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
    {
        // INNER JOIN 4 bảng, bốc 1 phát toàn bộ khối dữ liệu phẳng để Dapper map thẳng lên DTO.
        // Các cột viết thường theo chuẩn Postgres, alias PascalCase để khớp property (Dapper match case-insensitive).
        const string sql = @"
            SELECT
                a.id                                                            AS AppointmentId,
                a.token                                                         AS BookingRef,
                a.staffid                                                       AS StaffId,
                st.name                                                         AS StaffName,
                st.title                                                        AS StaffTitle,
                a.starttime                                                     AS StartTime,
                a.serviceend                                                    AS ServiceEnd,
                a.waitingend                                                    AS WaitingEnd,
                a.endtime                                                       AS EndTime,
                a.status                                                        AS Status,
                a.iswalkin                                                      AS IsWalkIn,
                a.bookingsource                                                 AS BookingSource,
                COALESCE(a.priceatbooking, '')                                  AS PriceAtBooking,
                a.customerid                                                    AS CustomerId,
                c.fullname                                                      AS CustomerName,
                c.phone                                                         AS CustomerPhone,
                COALESCE(c.noshowcount, 0)                                      AS NoShowCount,
                s.name                                                          AS ServiceName,
                (s.serviceminutes
                    + COALESCE(s.waitingminutes, 0)
                    + COALESCE(s.stylingminutes, 0))                            AS TotalDurationMinutes,
                CASE WHEN COALESCE(s.waitingminutes, 0) > 0
                        OR COALESCE(s.stylingminutes, 0) > 0
                     THEN TRUE ELSE FALSE END                                   AS IsMultiPhase,
                s.ischemical                                                    AS IsChemical,
                s.iscutting                                                     AS IsCutting,
                s.maxparallelslots                                              AS MaxParallelSlots
            FROM appointments a
            INNER JOIN staffs    st ON a.staffid    = st.id
            INNER JOIN customers c  ON a.customerid = c.id
            INNER JOIN services  s  ON a.serviceid  = s.id
            WHERE a.starttime >= @StartUtc
              AND a.starttime <= @EndUtc
              -- Lịch đã hủy thì đã trả slot về pool -> không vẽ lên Timeline.
              -- Vẫn giữ 'NoShow' vì slot đó đã bị chiếm thực tế, lễ tân cần thấy để đối soát.
              AND a.status <> 'Cancelled'
            ORDER BY st.name ASC, a.starttime ASC;";
        try
        {
            await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);

            // CommandDefinition để truyền CancellationToken xuống tận tầng Npgsql, hủy query khi client ngắt kết nối.
            var command = new CommandDefinition(
                sql,
                new { StartUtc = startUtc.ToUniversalTime(), EndUtc = endUtc.ToUniversalTime() },
                cancellationToken: cancellationToken);

            // Dapper bốc các mốc timestamptz lên dạng DateTimeOffset offset UTC (+00:00).
            var rawResult = await connection.QueryAsync<AppointmentTimelineDto>(command);

            // Ép 4 mốc 3-Phase từ UTC về đúng giờ treo tường Berlin (tự bù DST +01:00/+02:00)
            // để UI Timeline vẽ đúng vị trí cột giờ nước Đức, khớp comment "giờ Berlin" của DTO.
            // Dùng 'with' của record: chỉ đè lại 4 cột giờ, các cột còn lại copy nguyên.
            var timeline = rawResult.Select(dto => dto with
            {
                StartTime = TimeZoneInfo.ConvertTime(dto.StartTime, BerlinZone),
                ServiceEnd = TimeZoneInfo.ConvertTime(dto.ServiceEnd, BerlinZone),
                WaitingEnd = TimeZoneInfo.ConvertTime(dto.WaitingEnd, BerlinZone),
                EndTime = TimeZoneInfo.ConvertTime(dto.EndTime, BerlinZone),
                // GDPR: ẩn danh sẵn 1 lần tại đây -> UI vẽ khối lịch khỏi cắt chuỗi mỗi lần re-render
                MaskedCustomerName = AppointmentTimelineDto.MaskName(dto.CustomerName)
            }).ToList();

            return Result<IReadOnlyList<AppointmentTimelineDto>>.Success(timeline);
        }
        catch (Exception ex)
        {
            // Phòng thủ hạ tầng: gói trọn mọi lỗi sập mạng/gãy kết nối/nổ query vào Result chuẩn hệ thống
            return Result<IReadOnlyList<AppointmentTimelineDto>>.Failure(
                $"{RepoErrors.TimelineAppointmentsFetchFailed.Description} | Details: {ex.Message}",
                RepoErrors.TimelineAppointmentsFetchFailed);
        }
    }

    public async Task<Result<Guid>> InsertAppointmentAsync(Appointment appointment, IDbTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = @"
            INSERT INTO appointments (
            id, customerid, serviceid, staffid, token,
            starttime, serviceend, waitingend, endtime,
            priceatbooking, status, iswalkin, bookingsource, notesfromcustomer, createdat
            )
            VALUES (
            @Id, @CustomerId, @ServiceId, @StaffId, @Token,
            @StartTime, @ServiceEnd, @WaitingEnd, @EndTime,
            @PriceAtBooking, @Status, @IsWalkIn, @BookingSource, @NotesFromCustomer, @CreatedAt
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
                    // Nguồn đặt suy TRỰC TIẾP từ cờ IsWalkIn (1 chân lý): vãng lai -> 'WalkIn', còn lại giữ 'Online'
                    // như trước (khớp DEFAULT cũ). Chốt chặn chk_appointments_bookingsource ở Scripts0006.
                    BookingSource = appointment.IsWalkIn ? "WalkIn" : "Online",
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

    public async Task<Result<Appointment>> GetByIdAsync(Guid id, IDbTransaction? transaction,
        CancellationToken cancellationToken)
    {
        // Alias cột thường Postgres -> PascalCase khớp record AppointmentRow (Dapper match case-insensitive)
        string sql = @"
            SELECT
                id                              AS Id,
                customerid                      AS CustomerId,
                serviceid                       AS ServiceId,
                staffid                         AS StaffId,
                token                           AS Token,
                starttime                       AS StartTime,
                serviceend                      AS ServiceEnd,
                waitingend                      AS WaitingEnd,
                endtime                         AS EndTime,
                COALESCE(priceatbooking, '')    AS PriceAtBooking,
                status                          AS Status,
                iswalkin                        AS IsWalkIn,
                notesfromcustomer               AS NotesFromCustomer,
                createdat                       AS CreatedAt
            FROM appointments
            WHERE id = @Id";

        // FOR UPDATE chỉ có tác dụng bên trong transaction -> chỉ gắn khi được cấp transaction (pessimistic lock)
        sql += transaction is not null ? " FOR UPDATE;" : ";";

        try
        {
            AppointmentRow? row;
            if (transaction is not null)
            {
                // Chạy trên chính connection của transaction để FOR UPDATE khóa được dòng trong phạm vi giao dịch
                var txConnection = transaction.Connection;
                if (txConnection is null)
                {
                    return Result<Appointment>.Failure(
                        $"{RepoErrors.AppointmentFetchByIdFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                        RepoErrors.AppointmentFetchByIdFailed);
                }

                row = await txConnection.QueryFirstOrDefaultAsync<AppointmentRow>(
                    new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: cancellationToken));
            }
            else
            {
                await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
                row = await connection.QueryFirstOrDefaultAsync<AppointmentRow>(
                    new CommandDefinition(sql, new { Id = id }, cancellationToken: cancellationToken));
            }

            if (row is null)
            {
                return Result<Appointment>.Failure(AppointmentErrors.NotFound);
            }

            // Rehydrate aggregate: ctor lõi tự chuẩn hóa 4 mốc về UTC tròn phút (EnsureNormalizedUtc)
            var appointment = Appointment.Restore(
                row.Id, row.CustomerId, row.ServiceId, row.StaffId, row.Token,
                row.StartTime, row.ServiceEnd, row.WaitingEnd, row.EndTime,
                row.PriceAtBooking, row.Status, row.IsWalkIn, row.NotesFromCustomer, row.CreatedAt);

            return Result<Appointment>.Success(appointment);
        }
        catch (Exception ex)
        {
            return Result<Appointment>.Failure(
                $"{RepoErrors.AppointmentFetchByIdFailed.Description} | Details: {ex.Message}",
                RepoErrors.AppointmentFetchByIdFailed);
        }
    }

    public async Task<Result> UpdateAppointmentAsync(Appointment appointment, IDbTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = @"
            UPDATE appointments
            SET staffid    = @StaffId,
                starttime  = @StartTime,
                serviceend = @ServiceEnd,
                waitingend = @WaitingEnd,
                endtime    = @EndTime
            WHERE id = @Id;";
        try
        {
            // Trích xuất IDbConnection từ con Transaction được tầng Application cấp phát sang
            var connection = transaction.Connection;
            if (connection is null)
            {
                return Result.Failure(
                    $"{RepoErrors.AppointmentUpdateFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                    RepoErrors.AppointmentUpdateFailed);
            }

            var affectedRows = await connection.ExecuteAsync(
                new CommandDefinition(
                    sql,
                    new
                    {
                        appointment.Id,
                        appointment.StaffId,
                        // Ép chặt kiểu múi giờ trước khi nện xuống cột TIMESTAMPTZ (entity đã UTC nên đây là idempotent)
                        StartTime = appointment.StartTime.ToUniversalTime(),
                        ServiceEnd = appointment.ServiceEnd.ToUniversalTime(),
                        WaitingEnd = appointment.WaitingEnd.ToUniversalTime(),
                        EndTime = appointment.EndTime.ToUniversalTime()
                    },
                    transaction,
                    cancellationToken: cancellationToken));

            // Không dòng nào bị đụng -> ca đã bị xóa/không đúng Id giữa chừng
            if (affectedRows == 0)
            {
                return Result.Failure(AppointmentErrors.NotFound);
            }

            return Result.Success();
        }
        catch (NpgsqlException ex) when (ex.SqlState == "40001")
        {
            // Nghẽn mạch tranh chấp Serializable (Npgsql 40001) -> báo xung đột tạm thời cho UI thử lại
            return Result.Failure(AppointmentErrors.ConcurrentCollision);
        }
        catch (Exception ex)
        {
            // Phòng thủ hạ tầng: gói trọn mọi lỗi sập mạng/gãy kết nối/nổ Constraint vào Result chuẩn
            return Result.Failure(
                $"{RepoErrors.AppointmentUpdateFailed.Description} | Details: {ex.Message}",
                RepoErrors.AppointmentUpdateFailed);
        }
    }

    public async Task<Result<bool>> HasCustomerOverlapAsync(Guid customerId, DateTime startUtc, DateTime endUtc,
        Guid? excludeAppointmentId, IDbTransaction transaction, CancellationToken cancellationToken)
    {
        // Interval-overlap CHUNG với Client: 1 khách trùng giờ khi starttime < @EndUtc && endtime > @StartUtc.
        // Chỉ soi ca 'Confirmed' (đồng bộ GetExistingAppointmentsAsync); Cancelled đã trả slot, NoShow không kẹp khách nữa.
        // @ExcludeId: loại chính ca đang kéo khỏi phép so (mirror excludeAppointmentId của BuildTimelines).
        string sql = @"
            SELECT EXISTS (
                SELECT 1
                FROM appointments
                WHERE customerid = @CustomerId
                  AND status = 'Confirmed'
                  AND starttime < @EndUtc
                  AND endtime   > @StartUtc";
        if (excludeAppointmentId.HasValue)
        {
            sql += " AND id <> @ExcludeId";
        }

        sql += ");";
        try
        {
            // Chạy trên connection của transaction để check + ghi nằm chung 1 giao dịch Serializable (nguyên tử, chống race)
            var connection = transaction.Connection;
            if (connection is null)
            {
                return Result<bool>.Failure(
                    $"{RepoErrors.ExistingAppointmentsFetchFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                    RepoErrors.ExistingAppointmentsFetchFailed);
            }

            var hasOverlap = await connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        CustomerId = customerId,
                        // Ép chặt Kind=Utc trước khi so với cột TIMESTAMPTZ (Npgsql yêu cầu mốc UTC tường minh)
                        StartUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc),
                        EndUtc = DateTime.SpecifyKind(endUtc, DateTimeKind.Utc),
                        ExcludeId = excludeAppointmentId
                    },
                    transaction,
                    cancellationToken: cancellationToken));

            return Result<bool>.Success(hasOverlap);
        }
        catch (Exception ex)
        {
            return Result<bool>.Failure(
                $"{RepoErrors.ExistingAppointmentsFetchFailed.Description} | Details: {ex.Message}",
                RepoErrors.ExistingAppointmentsFetchFailed);
        }
    }

    public async Task<Result> UpdateStatusAsync(Guid id, IDbTransaction transaction, string newStatus,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
        UPDATE appointments
        SET status = @NewStatus
        WHERE id = @Id;";
        try
        {
            var connection = transaction.Connection;
            if (connection is null)
            {
                return Result.Failure(
                    $"{RepoErrors.ExistingAppointmentsFetchFailed.Description} | Lỗi: Connection của Transaction đã bị đóng hoặc vô hiệu.",
                    RepoErrors.AppointmentUpdateFailed);
            }

            var affectedRows = await connection.ExecuteAsync(
                new CommandDefinition(
                    sql,
                    new
                    {
                        Id = id,
                        NewStatus = newStatus
                    },
                    transaction,
                    cancellationToken: cancellationToken));

            // Không dòng nào bị đụng -> ca đã bị xóa hoặc sai Id giữa chừng
            if (affectedRows == 0)
            {
                return Result.Failure(AppointmentErrors.NotFound);
            }

            return Result.Success();
        }
        catch (NpgsqlException ex) when (ex.SqlState == "40001")
        {
            // Nghẽn mạch tranh chấp Serializable (Npgsql 40001) -> báo xung đột tạm thời cho UI thử lại
            return Result.Failure(AppointmentErrors.ConcurrentCollision);
        }
        catch (Exception ex)
        {
            // Phòng thủ hạ tầng: gói trọn mọi lỗi sập mạng/gãy kết nối/nổ Constraint vào Result chuẩn
            return Result.Failure(
                $"{RepoErrors.AppointmentUpdateFailed.Description} | Details: {ex.Message}",
                RepoErrors.AppointmentUpdateFailed);
        }
    }

    // Row phẳng để Dapper map cột SQL -> rồi đẩy qua Appointment.Restore (rehydrate aggregate)
    private sealed record AppointmentRow(
        Guid Id,
        Guid CustomerId,
        Guid ServiceId,
        Guid StaffId,
        string Token,
        DateTime StartTime,
        DateTime ServiceEnd,
        DateTime WaitingEnd,
        DateTime EndTime,
        string PriceAtBooking,
        string Status,
        bool IsWalkIn,
        string? NotesFromCustomer,
        DateTime CreatedAt);
}