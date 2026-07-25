using System.Data;
using FluentValidation;
using FriseurBooking.Application.Common.Helpers;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Domain.ValueObjects;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Constants;
using FriseurBooking.Domain.Contexts;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using FriseurBooking.Domain.Services;

namespace FriseurBooking.Application.Services;

public class BookingService(
    IDbConnectionFactory connectionFactory,
    IHairServiceRepository hairServiceRepository,
    ICustomerRepository customerRepository,
    IAppointmentRepository appointmentRepository,
    IStaffRepository staffRepository,
    IValidator<GetAvailableSlotsRequest> getAvailableSlotsRequestValidator,
    IValidator<CreateBookingRequest> createBookingRequestValidator,
    IDateTimeProvider dateTimeProvider)
    : IBookingService
{
    private const int TotalBlocksInDay = 20;

    // Bốc roster thợ THẬT đang hoạt động (kèm năng lực) rồi quy về StaffCapability để bơm vào Engine.
    // Engine per-staff cần biết "thợ nào cắt/hóa chất được" để lọc ứng viên.
    private async Task<Result<IReadOnlyList<StaffCapability>>> BuildRosterAsync(CancellationToken cancellationToken)
    {
        var staffResult = await staffRepository.GetActiveStaffAsync(cancellationToken);
        if (staffResult.IsFailure)
        {
            return Result<IReadOnlyList<StaffCapability>>.Failure(staffResult.ErrorInfo);
        }

        var roster = staffResult.Value
            .Select(s => new StaffCapability(s.Id, s.IsCutting, s.IsChemical))
            .ToList()
            .AsReadOnly();
        return Result<IReadOnlyList<StaffCapability>>.Success(roster);
    }

    public async Task<Result<AvailableSlotsResponse>> GetAvailableSlotsAsync(GetAvailableSlotsRequest request,
        CancellationToken cancellationToken = default)
    {
        // ==========================================
        // 📑 BƯỚC 1: GÁC CỔNG ĐẦU VÀO (FLUENTVALIDATION)
        // ==========================================
        var validationResult = await getAvailableSlotsRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            var errors = validationResult.Errors
                .Select(e => new ValidationError(e.PropertyName, e.ErrorMessage))
                .ToList()
                .AsReadOnly();
            return Result<AvailableSlotsResponse>.ValidationError(errors);
        }

        // ==========================================
        // 1. LẤY CẤU HÌNH VÀ KHỞI TẠO ĐỐI TƯỢNG DOMAIN
        // ==========================================

        // Lấy cấu hình thời gian (phút) của dịch vụ được yêu cầu
        var serviceTimeConfigResult =
            await hairServiceRepository.GetServiceTimeConfigAsync(request.ServiceId, cancellationToken);
        if (serviceTimeConfigResult.IsFailure)
        {
            return Result<AvailableSlotsResponse>.Failure(serviceTimeConfigResult.ErrorInfo);
        }

        var serviceTimeConfig = serviceTimeConfigResult.Value;

        // Quy đổi tổng số phút cấu hình thô thành các khối block (mỗi block tương ứng 30 phút)
        var newServiceSegment = AppointmentTimeSegment.CreateFromMinutes(
            serviceTimeConfig.ServiceMinutes,
            serviceTimeConfig.WaitingMinutes,
            serviceTimeConfig.StylingMinutes,
            serviceTimeConfig.BufferMinutes);

        // ==========================================
        // 2. TÍNH TOÁN VÀ PHÂN BỔ TẢI CỦA CÁC LỊCH HẸN HIỆN TẠI (LỊCH CŨ)
        // ==========================================

        var existingAppointmentsResult =
            await appointmentRepository.GetExistingAppointmentsAsync(request.Date, cancellationToken: cancellationToken);
        if (existingAppointmentsResult.IsFailure)
        {
            return Result<AvailableSlotsResponse>.Failure(existingAppointmentsResult.ErrorInfo);
        }

        // Bốc roster thợ thật để Engine dựng timeline PER-STAFF (mỗi thợ 1 timeline bận riêng)
        var rosterResult = await BuildRosterAsync(cancellationToken);
        if (rosterResult.IsFailure)
        {
            return Result<AvailableSlotsResponse>.Failure(rosterResult.ErrorInfo);
        }

        // Gọi Domain dựng bản đồ tải per-staff trên RAM
        var timelinesCtx = BookingEngine.BuildTimelines(existingAppointmentsResult.Value, rosterResult.Value);

        // ==========================================
        // 3. TÍNH TOÁN BỐI CẢNH THỜI GIAN THỰC TẠI ĐỨC
        // ==========================================

        // Bốc giờ thời gian thực tại Đức ra để đối chiếu
        DateTime berlinNow = dateTimeProvider.GetBerlinNow();
        DateOnly berlinToday = DateOnly.FromDateTime(berlinNow);

        int cutoffBlockIdx = -1;

        // Kiểm tra nếu khách đặt lịch cho chính ngày hôm nay
        if (request.Date == berlinToday)
        {
            // DÙNG DateTime (KHÔNG TimeOnly): TimeOnly.AddMinutes WRAP qua nửa đêm -> 23:30+45' = 00:15
            // -> block ÂM -> cutoff hỏng -> nhả nhầm toàn bộ slot đã qua. Nếu lead time đẩy sang ngày mai
            // thì hôm nay chặn sạch (cutoff = TotalBlocksInDay -> mọi block i <= nó đều bị loại).
            var earliestAllowableTime = berlinNow.AddMinutes(45); // 45p Lead Time
            cutoffBlockIdx = DateOnly.FromDateTime(earliestAllowableTime) > request.Date
                ? TotalBlocksInDay
                : AppointmentTimeSegment.ConvertTimeToBlockIndex(earliestAllowableTime);
        }

        // Tính toán khoảng cách ngày nhằm phục vụ quy tắc giữ chỗ phòng thủ cho các ca lớn từ xa
        int daysUntilBooking = request.Date.DayNumber - berlinToday.DayNumber;

        // Đóng gói toàn bộ bối cảnh dữ liệu đầu vào thành một Request Context bất biến
        var bookingRequestCtx = new BookingRequestCtx(
            CutoffBlockIdx: cutoffBlockIdx,
            DaysUntilBooking: daysUntilBooking,
            ServiceTimeConfig: serviceTimeConfig,
            NewServiceSegment: newServiceSegment
        );

        // ==========================================
        // 4. QUÉT CHỈ MỤC & ĐẨY TRỌNG TRÁCH XÁC THỰC CHO DOMAIN
        // ==========================================
        var resultSlots = new List<string>();

        // Mô phỏng thử nghiệm đặt lịch tại từng chỉ mục thời gian (i) trong ngày
        for (int i = 0; i < TotalBlocksInDay; i++)
        {
            // Goi Domain Engine kiem tra khoang thoi gian dịch làm dịch vụ có slot hợp lệ.
            if (BookingEngine.IsSlotValid(i, bookingRequestCtx, timelinesCtx))
            {
                // Nếu hợp lệ, dịch index ngược thành chuỗi hiển thị (Vd: "09:30") đổ lên Blazor
                resultSlots.Add(AppointmentTimeSegment.ConvertBlockIndexToTimeString(i));
            }
        }

        var response = new AvailableSlotsResponse { AvailableSlots = resultSlots };
        return Result<AvailableSlotsResponse>.Success(response);
    }

    // ==========================================================
    // KHÁCH VÃNG LAI "LAUFKUNDSCHAFT" (Ticket 10E) — placeholder chung cho MỌI ca walk-in 1-chạm.
    // Popover không gom thông tin khách -> ca gắn vào 1 khách hệ thống duy nhất. Upsert idempotent
    // theo SĐT (ON CONFLICT phone) nên mọi walk-in dồn về đúng 1 dòng, không phình bảng customers.
    // SĐT sentinel qua được regex Domain (^\+49[1-9]\d{5,11}$) nhưng không là số Đức thật -> né đụng khách.
    // ==========================================================
    // public: AppointmentService.ChangeStatusAsync mượn đúng Id sentinel này để MIỄN phạt No-Show cho
    // khách vãng lai (Laufkundschaft) — mọi ca walk-in dồn về 1 dòng, cộng phạt sẽ phình vô nghĩa.
    public static readonly Guid WalkInCustomerId = new("00000000-0000-0000-0000-0000000000AA");
    private const string WalkInCustomerName = "Laufkundschaft";
    private const string WalkInCustomerPhone = "+491000000000";

    public async Task<Result<Guid>> CreateWalkinBookingAsync(CreateWalkinBookingRequest request,
        CancellationToken cancellationToken = default)
    {
        // ==========================================
        // 📑 BƯỚC 1: GÁC CỔNG ĐẦU VÀO (không qua FluentValidation — đầu vào tối giản, gác tay)
        // ==========================================
        if (request.StaffId == Guid.Empty)
        {
            // Walk-in phải đổ vào cột 1 thợ THẬT (lễ tân đã chạm) — Sảnh chờ ảo không phải đích.
            return Result<Guid>.Failure(StaffErrors.InvalidStaffId.Description, StaffErrors.InvalidStaffId);
        }
        if (request.ServiceId == Guid.Empty)
        {
            return Result<Guid>.Failure(AppointmentErrors.InvalidServiceId.Description, AppointmentErrors.InvalidServiceId);
        }

        // ==========================================
        // 🧼 BƯỚC 2: GỌT RỬA & CHUẨN HÓA MÚI GIỜ (mirror CreateBookingAsync)
        // ==========================================
        var berlinZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var berlinTimeOffset = TimeZoneInfo.ConvertTime(request.StartTime, berlinZone);
        var targetDate = DateOnly.FromDateTime(berlinTimeOffset.DateTime);

        var sanitizedBerlinTime = new DateTime(
            berlinTimeOffset.Year, berlinTimeOffset.Month, berlinTimeOffset.Day,
            berlinTimeOffset.Hour, berlinTimeOffset.Minute, 0, 0, DateTimeKind.Unspecified);
        var sanitizedStartTime = TimeZoneInfo.ConvertTimeToUtc(sanitizedBerlinTime, berlinZone);

        // ==========================================
        // ⚡ BƯỚC 3: MỞ SERIALIZABLE TRANSACTION (re-validate + ghi là 1 khối nguyên tử)
        // ==========================================
        await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        // ==========================================
        // 🧠 BƯỚC 4: ĐỌC CẤU HÌNH DỊCH VỤ — pha Ủ/Styling/Buffer + GIÁ + NĂNG LỰC lấy từ DB (chân lý),
        //           chỉ pha Service bị OVERRIDE bằng ServiceMinutes sau ±15' của lễ tân (Q3).
        // ==========================================
        var serviceTimeConfigResult =
            await hairServiceRepository.GetServiceTimeConfigAsync(request.ServiceId, cancellationToken);
        if (serviceTimeConfigResult.IsFailure)
        {
            return Result<Guid>.Failure(serviceTimeConfigResult.ErrorInfo);
        }

        var serviceTimeConfig = serviceTimeConfigResult.Value;
        if (serviceTimeConfig is null)
        {
            return Result<Guid>.Failure(AppointmentErrors.InvalidServiceId.Description, AppointmentErrors.InvalidServiceId);
        }

        // Pha Service = giá trị sau ±15' (sàn 15' để không nặn segment 0 block); các pha khác giữ nguyên DB.
        var effectiveServiceMinutes = Math.Max(15, request.ServiceMinutes);
        var newServiceSegment = AppointmentTimeSegment.CreateFromMinutes(
            effectiveServiceMinutes,
            serviceTimeConfig.WaitingMinutes,
            serviceTimeConfig.StylingMinutes,
            serviceTimeConfig.BufferMinutes);

        // ==========================================
        // 📐 BƯỚC 5: DỰNG TIMELINE TẢI CẢ TIỆM PER-STAFF (để soi năng lực + double-book thợ đích)
        // ==========================================
        var existingAppointmentsResult =
            await appointmentRepository.GetExistingAppointmentsAsync(targetDate, cancellationToken: cancellationToken);
        if (existingAppointmentsResult.IsFailure)
        {
            return Result<Guid>.Failure(existingAppointmentsResult.ErrorInfo);
        }

        var rosterResult = await BuildRosterAsync(cancellationToken);
        if (rosterResult.IsFailure)
        {
            return Result<Guid>.Failure(rosterResult.ErrorInfo);
        }

        var timelinesCtx = BookingEngine.BuildTimelines(existingAppointmentsResult.Value, rosterResult.Value);

        // Bối cảnh gác cổng LỄ TÂN: KHÔNG 45p Lead Time. Chỉ chặn cắm vào block đã TRÔI QUA.
        // cutoff = block hiện tại − 1 -> block đang chạy VẪN cho cắm (khớp OnEmptySlotClick client: startBlock >= currentBlock).
        DateTime berlinNow = dateTimeProvider.GetBerlinNow();
        DateOnly berlinToday = DateOnly.FromDateTime(berlinNow);

        int cutoffBlockIdx = -1;
        if (targetDate == berlinToday)
        {
            cutoffBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.FromDateTime(berlinNow)) - 1;
        }

        int daysUntilBooking = targetDate.DayNumber - berlinToday.DayNumber;

        var reqCtx = new BookingRequestCtx(
            CutoffBlockIdx: cutoffBlockIdx,
            DaysUntilBooking: daysUntilBooking,
            ServiceTimeConfig: serviceTimeConfig,
            NewServiceSegment: newServiceSegment,
            // ADMIN OVERRIDE: thả L3 (Golden Hour) + L7/L8 (chống phân mảnh) — boss là chân lý tại quầy.
            Context: BookingContext.AdminOverride,
            // Soi ĐÚNG thân thợ lễ tân đã chạm (năng lực + va chạm), không auto-gán như luồng online.
            TargetStaffId: request.StaffId
        );

        // ==========================================
        // 🚦 BƯỚC 6: RE-VALIDATE SLOT — CHO double-book (Q1) nhưng CHẶN lệch vai (Q5) + quá khứ + giờ đóng.
        // StaffColumnBusy = thợ đích đã kẹt ca -> ĐÂY chính là double-book mà walk-in CHỦ ĐÍCH cho phép.
        // Các lý do còn lại (StaffNotCapable / PastCutoff / AfterClosingTime) vẫn chặn hẳn để ca không
        // "tạo rồi biến mất" khi server chối.
        // ==========================================
        int targetBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.FromDateTime(sanitizedBerlinTime));
        var slotReason = BookingEngine.ValidateSlot(targetBlockIdx, reqCtx, timelinesCtx);
        if (slotReason != ValidationReason.Valid && slotReason != ValidationReason.StaffColumnBusy)
        {
            var error = AppointmentErrors.FromReason(slotReason);
            return Result<Guid>.Failure(error.Description, error);
        }

        // ==========================================
        // 👥 BƯỚC 7: UPSERT KHÁCH PLACEHOLDER "Laufkundschaft" (idempotent theo SĐT sentinel)
        // ==========================================
        var walkInCustomerResult = Customer.Create(WalkInCustomerId, WalkInCustomerName, WalkInCustomerPhone, email: null);
        if (walkInCustomerResult.IsFailure)
        {
            return Result<Guid>.Failure(walkInCustomerResult.ErrorInfo);
        }

        var customerIdResult =
            await customerRepository.UpsertCustomerAsync(walkInCustomerResult.Value, transaction, cancellationToken);
        if (customerIdResult.IsFailure)
        {
            return Result<Guid>.Failure(customerIdResult.ErrorInfo);
        }

        // ==========================================
        // 📅 BƯỚC 8: CHỐT ĐƠN — footprint block 30' KHỚP Engine (mirror CreateBookingAsync).
        //           Double-book (Q1) -> KHÔNG chạy HasCustomerOverlap: khách placeholder ôm nhiều ca là bình thường.
        // ==========================================
        const int blockMinutes = 30;
        var serviceBlocks = Math.Max(1, newServiceSegment.ServiceBlocks);
        var serviceEnd = sanitizedStartTime.AddMinutes(serviceBlocks * blockMinutes);
        var waitingEnd = serviceEnd.AddMinutes(newServiceSegment.WaitingBlocks * blockMinutes);
        var appointmentEndTime = waitingEnd.AddMinutes(newServiceSegment.StylingBlocks * blockMinutes);

        var appointmentResult = Appointment.CreateWalkIn(
            customerId: customerIdResult.Value,
            serviceId: request.ServiceId,
            staffId: request.StaffId,
            startTime: sanitizedStartTime,
            serviceEnd: serviceEnd,
            waitingEnd: waitingEnd,
            endTime: appointmentEndTime,
            priceAtBooking: serviceTimeConfig.DisplayPrice,
            notesFromCustomer: null
        );

        if (appointmentResult.IsFailure)
        {
            return Result<Guid>.Failure(appointmentResult.ErrorInfo);
        }

        var appointment = appointmentResult.Value;
        try
        {
            var insertResult =
                await appointmentRepository.InsertAppointmentAsync(appointment, transaction, cancellationToken);
            if (insertResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result<Guid>.Failure(insertResult.ErrorInfo);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result<Guid>.Success(appointment.Id);
        }
        catch (Exception)
        {
            // Phòng thủ giây cuối nếu đứt mạng vật lý giữa chừng lúc đang ghi
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<Result<Guid>> CreateBookingAsync(CreateBookingRequest request,
        CancellationToken cancellationToken = default)
    {
        // ==========================================
        // 📑 BƯỚC 1: GÁC CỔNG ĐẦU VÀO (FLUENTVALIDATION)
        // ==========================================
        var validationResult = await createBookingRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            var errors = validationResult.Errors
                .Select(e => new ValidationError(e.PropertyName, e.ErrorMessage))
                .ToList()
                .AsReadOnly();
            return Result<Guid>.ValidationError(errors);
        }

        // ==========================================
        // 🧼 BƯỚC 2: GỌT RỬA VÀ CHUẨN HÓA DỮ LIỆU
        // ==========================================
        var berlinZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        // 1. Chuyển đổi Request Time về đúng múi giờ Berlin (Giữ nguyên gốc DateTimeOffset của .NET)
        var berlinTimeOffset = TimeZoneInfo.ConvertTime(request.StartTime, berlinZone);

        // 2. Lấy ra NGÀY VẬT LÝ thực tế tại nước Đức trước khi bị UTC kéo lùi giờ
        var targetDate = DateOnly.FromDateTime(berlinTimeOffset.DateTime);

        // 3. Gọt sạch số giây và mili-giây trên kim đồng hồ nước Đức
        var sanitizedBerlinTime = new DateTime(
            berlinTimeOffset.Year, berlinTimeOffset.Month, berlinTimeOffset.Day,
            berlinTimeOffset.Hour, berlinTimeOffset.Minute, 0, 0, DateTimeKind.Unspecified);

        // 4. Quy đổi cục đã sạch về lại UTC chuẩn chỉ để nạp xuống Postgres TIMESTAMPTZ
        var sanitizedStartTime = TimeZoneInfo.ConvertTimeToUtc(sanitizedBerlinTime, berlinZone);
        // Chuẩn hóa sdt về chuẩn quốc tế +49...
        string normalizedPhone = PhoneHelper.NormalizeGermanPhone(request.Phone);

        // ==========================================
        // ⚡ BƯỚC 3: MỞ ĐƯỜNG ỐNG VÀ KÍCH HOẠT TRANSACTION SERIALIZABLE ASYNC
        // ==========================================
        await using var connection = await connectionFactory.CreateConnectionAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        // ==========================================
        // 🧠 BƯỚC 4: ĐỌC CẤU HÌNH THỜI GIAN TRÊN RAM
        // ==========================================
        var serviceTimeConfigResult =
            await hairServiceRepository.GetServiceTimeConfigAsync(request.ServiceId, cancellationToken);
        if (serviceTimeConfigResult.IsFailure)
        {
            return Result<Guid>.Failure(serviceTimeConfigResult.ErrorInfo);
        }

        var serviceTimeConfig = serviceTimeConfigResult.Value;
        var newServiceSegment = AppointmentTimeSegment.CreateFromMinutes(
            serviceTimeConfig.ServiceMinutes,
            serviceTimeConfig.WaitingMinutes,
            serviceTimeConfig.StylingMinutes,
            serviceTimeConfig.BufferMinutes);

        // ==========================================
        // 📐 BƯỚC 5: TRIỆU HỒI DOMAIN CHECK TẢI TỔNG CỦA CẢ TIỆM (SALON POOL)
        // ==========================================
        // Lôi sạch lịch cũ của cả tiệm lên (Dữ liệu của toàn bộ thợ gộp lại để tính tổng tải gánh)
        var existingAppointmentsResult =
            await appointmentRepository.GetExistingAppointmentsAsync(targetDate, cancellationToken: cancellationToken);
        if (existingAppointmentsResult.IsFailure)
        {
            return Result<Guid>.Failure(existingAppointmentsResult.ErrorInfo);
        }

        // Bốc roster thợ thật để Engine dựng timeline PER-STAFF
        var rosterResult = await BuildRosterAsync(cancellationToken);
        if (rosterResult.IsFailure)
        {
            return Result<Guid>.Failure(rosterResult.ErrorInfo);
        }

        // Gọi bộ não Domain dựng bản đồ tải per-staff trên RAM
        var timelinesCtx = BookingEngine.BuildTimelines(existingAppointmentsResult.Value, rosterResult.Value);

        // Tính bối cảnh gác cổng thời gian thực nước Đức
        DateTime berlinNow = dateTimeProvider.GetBerlinNow();
        DateOnly berlinToday = DateOnly.FromDateTime(berlinNow);

        int cutoffBlockIdx = -1;
        if (targetDate == berlinToday)
        {
            // DateTime (KHÔNG TimeOnly): tránh wrap nửa đêm làm block âm -> cho đặt nhầm vào giờ đã qua.
            var earliestTime = berlinNow.AddMinutes(45); // 45p Lead Time
            cutoffBlockIdx = DateOnly.FromDateTime(earliestTime) > targetDate
                ? TotalBlocksInDay
                : AppointmentTimeSegment.ConvertTimeToBlockIndex(earliestTime);
        }

        int daysUntilBooking = targetDate.DayNumber - berlinToday.DayNumber;

        // Đóng gói tham số Context gọn gàng cho Domain
        var reqCtx = new BookingRequestCtx(
            CutoffBlockIdx: cutoffBlockIdx,
            DaysUntilBooking: daysUntilBooking,
            ServiceTimeConfig: serviceTimeConfig,
            NewServiceSegment: newServiceSegment
        );

        int targetBlockIdx = AppointmentTimeSegment.ConvertTimeToBlockIndex(TimeOnly.FromDateTime(sanitizedBerlinTime));
        // Domain kiểm tra xem Block được chọn hợp lệ.
        bool isSlotStillAvailable = BookingEngine.IsSlotValid(targetBlockIdx, reqCtx, timelinesCtx);
        if (!isSlotStillAvailable)
        {
            return Result<Guid>.Failure(
                AppointmentErrors.TimeSlotOccupied.Description,
                AppointmentErrors.TimeSlotOccupied);
        }

        // AUTO-GÁN THỢ: chọn ngay 1 thợ hợp vai ít tải nhất còn rảnh -> ca online chiếm thân thợ thật
        // (không còn rơi vào Warteliste ảo), nhờ vậy per-staff thấy được ca này ở lần đặt kế tiếp.
        var assignedStaffId = BookingEngine.SelectLeastLoadedFreeStaff(targetBlockIdx, reqCtx, timelinesCtx);
        if (assignedStaffId is null)
        {
            // IsSlotValid đã pass nhưng không chọn được thân (đề phòng lệch) -> coi như slot vừa bị giật
            return Result<Guid>.Failure(
                AppointmentErrors.NoCapableStaffFree.Description,
                AppointmentErrors.NoCapableStaffFree);
        }

        // ==========================================
        // 👥 BƯỚC 6: ĐỒNG BỘ THÔNG TIN KHÁCH HÀNG (UPSERT)
        // ==========================================
        var customerResult = Customer.Create(Guid.NewGuid(), request.FullName, normalizedPhone, request.Email);
        if (customerResult.IsFailure)
        {
            return Result<Guid>.Failure(customerResult.ErrorInfo);
        }

        var customerIdResult =
            await customerRepository.UpsertCustomerAsync(customerResult.Value, transaction, cancellationToken);
        if (customerIdResult.IsFailure)
        {
            return Result<Guid>.Failure(customerIdResult.ErrorInfo);
        }

        // ==========================================
        // 📅 BƯỚC 7: CHỐT ĐƠN LỊCH HẸN (GÁN VÀO HÀNG CHỜ CHUNG) VÀ COMMIT
        // ==========================================
        // HỢP NHẤT MÔ HÌNH THỜI GIAN: lưu các mốc pha THEO ĐÚNG block footprint mà Engine validate
        // (newServiceSegment = CreateFromMinutes gộp buffer + làm tròn từng pha lên block 30').
        // Nhờ vậy render lưới, va chạm client (IsSlotFree/BuildSalonLoad) và server IsSlotValid cùng đọc
        // 1 sự thật -> hết "dead-gap 15'" + hết xanh-rồi-đỏ. EndTime KHÔNG hiển thị cho khách nên an toàn.
        const int blockMinutes = 30;
        var serviceBlocks = Math.Max(1, newServiceSegment.ServiceBlocks); // svc luôn chiếm ≥ 1 block (guard svc < 15')
        var serviceEnd = sanitizedStartTime.AddMinutes(serviceBlocks * blockMinutes);
        var waitingEnd = serviceEnd.AddMinutes(newServiceSegment.WaitingBlocks * blockMinutes);
        var appointmentEndTime = waitingEnd.AddMinutes(newServiceSegment.StylingBlocks * blockMinutes);

        // ==========================================
        // 🧍 HARD CONSTRAINT — CẤM TỰ TRÙNG LỊCH CÙNG 1 KHÁCH (Ticket 03B)
        // Khách quay lại (upsert khớp SĐT) không được ôm 2 ca chồng giờ. Nằm TRONG Serializable tx,
        // dùng CHUNG công thức interval-overlap với Client & reassign. Ca mới -> không loại trừ ai (exclude=null).
        // ==========================================
        var overlapResult = await appointmentRepository.HasCustomerOverlapAsync(
            customerIdResult.Value, sanitizedStartTime, appointmentEndTime,
            excludeAppointmentId: null, transaction, cancellationToken);
        if (overlapResult.IsFailure)
        {
            return Result<Guid>.Failure(overlapResult.ErrorInfo);
        }
        if (overlapResult.Value)
        {
            return Result<Guid>.Failure(
                AppointmentErrors.CustomerDoubleBooked.Description,
                AppointmentErrors.CustomerDoubleBooked);
        }

        var appointmentResult = Appointment.CreateNew(
            customerId: customerIdResult.Value,
            staffId: assignedStaffId.Value,
            serviceId: request.ServiceId,
            startTime: sanitizedStartTime,
            serviceEnd: serviceEnd,
            waitingEnd: waitingEnd,
            endTime: appointmentEndTime,
            priceAtBooking: serviceTimeConfig.DisplayPrice,
            notesFromCustomer: request.Notes
        );

        if (appointmentResult.IsFailure)
        {
            return Result<Guid>.Failure(appointmentResult.ErrorInfo);
        }

        var appointment = appointmentResult.Value;
        try
        {
            var insertResult =
                await appointmentRepository.InsertAppointmentAsync(appointment, transaction, cancellationToken);
            if (insertResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result<Guid>.Failure(insertResult.ErrorInfo);
            }

            await transaction.CommitAsync(cancellationToken);

            // TODO: Bắn Task ngầm gửi WhatsApp/SMS xác nhận lịch (Hangfire/Outbox ở Tuần 4)

            return Result<Guid>.Success(appointment.Id);
        }
        catch (Exception)
        {
            // Phòng thủ giây cuối nếu đứt mạng vật lý giữa chừng lúc đang ghi
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}