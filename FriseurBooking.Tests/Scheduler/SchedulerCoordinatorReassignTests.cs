using FluentAssertions;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.DTOs;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Enums;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Results;
using FriseurBooking.LandingPage.Components.Scheduler;
using FriseurBooking.LandingPage.Hubs;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.SignalR;
using Moq;

namespace FriseurBooking.Tests.Scheduler;

/// <summary>
/// Test tầng Coordinator của kéo-thả (Ticket 02d):
///  • OPTIMISTIC: vá lạc quan tức thì, snap-back khi server từ chối, broadcast SignalR khi OK.
///  • SMART BALANCED MAGNET SNAP: hút-về-giờ-gốc cho ca Sảnh chờ, tắt-magnet khi ô gốc bận,
///    ca đã-có-thợ luôn theo ngón tay. Kiểm cả preview (OnPreviewMoved) lẫn nơi thả (OnDrop) khớp nhau.
/// </summary>
public class SchedulerCoordinatorReassignTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly TestDate = new(2026, 7, 20);   // tháng 7 = CEST (UTC+2)
    private static readonly Guid HoaId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly SchedulerState _state = new();
    private readonly Mock<IAppointmentService> _apptServiceMock = new();
    private readonly Mock<IStaffService> _staffServiceMock = new();
    private readonly Mock<IPublicCatalogService> _catalogServiceMock = new();
    private readonly Mock<IBookingService> _bookingServiceMock = new();
    private readonly Mock<IDateTimeProvider> _dateTimeMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IClientProxy> _clientProxyMock = new();
    private readonly Mock<IHubContext<SchedulerHub>> _hubContextMock = new();
    private readonly SchedulerCoordinator _sut;

    private readonly Guid _apptId = Guid.NewGuid();

    public SchedulerCoordinatorReassignTests()
    {
        _dateTimeMock.Setup(x => x.BerlinTimeZone).Returns(Berlin);
        // 08:00 = trước giờ mở cửa -> cutoff âm -> rule "quá khứ" không chặn oan các test preview.
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(TestDate.ToDateTime(new TimeOnly(8, 0)));

        var clientsMock = new Mock<IHubClients>();
        clientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);
        _hubContextMock.Setup(h => h.Clients).Returns(clientsMock.Object);

        _state.SelectedDate = TestDate;
        // Per-staff: cột Hoa đa năng (cắt + hóa chất) -> capability không chặn oan; body-free mới quyết định.
        _state.AllStaff = new List<StaffDto>
        {
            new() { Id = HoaId, Name = "Hoa", Title = "Stylistin", IsCutting = true, IsChemical = true },
        };

        _sut = new SchedulerCoordinator(
            _state,
            _apptServiceMock.Object,
            _staffServiceMock.Object,
            _catalogServiceMock.Object,
            _bookingServiceMock.Object,
            _hubContextMock.Object,
            _currentUserMock.Object,
            _dateTimeMock.Object);
    }

    // ---------- Helpers ----------

    private static DateTimeOffset At(int hour, int minute)
    {
        var wall = TestDate.ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(wall, Berlin.GetUtcOffset(wall));
    }

    // Ca 30' đơn pha ở mốc (hour:minute); staffId = Empty -> Sảnh chờ, ngược lại đã có thợ.
    private AppointmentTimelineDto Appt(Guid id, Guid staffId, int hour, int minute, int durationMin = 30)
    {
        var start = At(hour, minute);
        var end = start.AddMinutes(durationMin);
        return new AppointmentTimelineDto
        {
            AppointmentId = id,
            StaffId = staffId,
            StaffName = staffId == SchedulerState.WartelisteStaffId ? "—" : "Hoa",
            StaffTitle = staffId == SchedulerState.WartelisteStaffId ? "Warteliste" : "Stylistin",
            StartTime = start,
            ServiceEnd = end,
            WaitingEnd = end,
            EndTime = end,
            Status = "Confirmed",
        };
    }

    // Ca 3-pha đầy đủ + cờ lane (cắt/hóa chất) — để test cap toàn tiệm mirror BookingEngine.
    private AppointmentTimelineDto ApptFull(Guid id, Guid staffId, int hour, int minute,
        int serviceMin, int waitingMin, int stylingMin,
        bool isChemical = false, bool isCutting = false, int maxParallel = 0, string status = "Confirmed")
    {
        var start = At(hour, minute);
        var svcEnd = start.AddMinutes(serviceMin);
        var waitEnd = svcEnd.AddMinutes(waitingMin);
        var end = waitEnd.AddMinutes(stylingMin);
        return new AppointmentTimelineDto
        {
            AppointmentId = id,
            StaffId = staffId,
            StaffName = staffId == SchedulerState.WartelisteStaffId ? "—" : "Hoa",
            StaffTitle = staffId == SchedulerState.WartelisteStaffId ? "Warteliste" : "Stylistin",
            StartTime = start,
            ServiceEnd = svcEnd,
            WaitingEnd = waitEnd,
            EndTime = end,
            Status = status,
            IsChemical = isChemical,
            IsCutting = isCutting,
            MaxParallelSlots = maxParallel,
        };
    }

    private void Seed(params AppointmentTimelineDto[] items) => _state.Appointments = items.ToList();

    private void SetupServiceSuccess() => _apptServiceMock
        .Setup(s => s.ReassignAndRescheduleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(Result.Success());

    private void VerifyNoBackendCall() => _apptServiceMock.Verify(s => s.ReassignAndRescheduleAsync(
        It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);

    // ==========================================================
    // OPTIMISTIC UI (ReassignAsync)
    // ==========================================================

    [Fact]
    public async Task ReassignAsync_Success_VaLacQuanVaBroadcast()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));   // Sảnh chờ 09:00
        SetupServiceSuccess();

        await _sut.ReassignAsync(_apptId, HoaId, At(10, 0));

        var updated = _state.Appointments.Single();
        updated.StaffId.Should().Be(HoaId);
        updated.StaffName.Should().Be("Hoa");          // đổi nhãn thợ từ danh bạ
        updated.StartTime.Should().Be(At(10, 0));      // tịnh tiến +1h
        updated.EndTime.Should().Be(At(10, 30));       // giữ nguyên duration 30'
        _state.ErrorMessage.Should().BeNull();

        _clientProxyMock.Verify(p => p.SendCoreAsync(
                SchedulerHub.AppointmentsChanged,
                It.Is<object[]>(a => (string)a[0] == "2026-07-20"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ReassignAsync_Broadcast_KemOriginIdCuaChinhMan()
    {
        // Chuông "double ding": payload phải mang originId của màn vừa thao tác, để chính màn đó
        // nhận lại tín hiệu mà KHÔNG kêu (chỉ máy khác mới kêu). OriginId là mã 32 ký tự hex của Guid.
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));
        SetupServiceSuccess();

        _sut.OriginId.Should().HaveLength(32);

        await _sut.ReassignAsync(_apptId, HoaId, At(10, 0));

        _clientProxyMock.Verify(p => p.SendCoreAsync(
                SchedulerHub.AppointmentsChanged,
                It.Is<object[]>(a => a.Length == 2 && (string)a[1] == _sut.OriginId),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ReassignAsync_ServerTuChoi_SnapBackVaKhongBroadcast()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));
        _apptServiceMock
            .Setup(s => s.ReassignAndRescheduleAsync(_apptId, HoaId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(AppointmentErrors.TimeSlotOccupied));

        var original = _state.Appointments;

        await _sut.ReassignAsync(_apptId, HoaId, At(10, 0));

        var reverted = _state.Appointments.Single();
        reverted.StaffId.Should().Be(SchedulerState.WartelisteStaffId);   // khối về đúng Sảnh chờ
        reverted.StartTime.Should().Be(At(9, 0));                         // và giờ cũ
        _state.Appointments.Should().BeSameAs(original);                  // khôi phục đúng tham chiếu ảnh chụp
        _state.ErrorMessage.Should().Be(AppointmentErrors.TimeSlotOccupied.Description);

        _clientProxyMock.Verify(p => p.SendCoreAsync(
            It.IsAny<string>(), It.IsAny<object[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReassignAsync_CaKhongTonTai_KhongGoiBackend()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));

        await _sut.ReassignAsync(Guid.NewGuid(), HoaId, At(10, 0));   // id lạ

        VerifyNoBackendCall();
    }

    // ==========================================================
    // TRUST BOUNDARY của OnDrop
    // ==========================================================

    [Fact]
    public async Task OnDrop_ChiSoCotNgoaiMien_KhongGoiBackend()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));
        _sut.OnDragStart(_apptId);

        await _sut.OnDrop(_apptId, staffIndex: 5, block: 2);   // chỉ có 1 cột

        VerifyNoBackendCall();
    }

    [Fact]
    public async Task OnDrop_BlockNgoaiGioMoCua_KhongGoiBackend()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 9, 0));
        _sut.OnDragStart(_apptId);

        await _sut.OnDrop(_apptId, staffIndex: 0, block: 20);   // 19:00 = đóng cửa, không phải start-block

        VerifyNoBackendCall();
    }

    // ==========================================================
    // SMART BALANCED MAGNET SNAP — preview (OnPreviewMoved)
    // ==========================================================

    [Fact]
    public void MagnetSnap_SanhCho_KeoXa_VanHutVeGioGoc()
    {
        // Thẻ Sảnh chờ đặt 10:00; kéo tới tận block 8 (13:00). Vì thẻ đến từ danh sách (Y vô nghĩa),
        // magnet KHÔNG dùng bán kính -> VẪN hút về 10:00 (gán thợ, giữ đúng giờ khách đã cam kết).
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 10, 0));
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 8);

        _state.DragPreview.Should().NotBeNull();
        _state.DragPreview!.StaffId.Should().Be(HoaId);
        _state.DragPreview.StartTime.Should().Be(At(10, 0));   // nam châm kéo về giờ gốc dù kéo xa
        _state.DragPreview.IsValid.Should().BeTrue();
    }

    [Fact]
    public void MagnetSnap_SanhCho_OGocBan_NhaTheoNgonTay()
    {
        // Cột Hoa đã có ca chiếm đúng 10:00–10:30 -> ô giờ gốc BẬN -> nhả theo ngón tay.
        var blocker = Appt(Guid.NewGuid(), HoaId, 10, 0);
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 10, 0), blocker);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 3);   // ngón tay 10:30

        _state.DragPreview!.StartTime.Should().Be(At(10, 30));   // KHÔNG hút về 10:00 (gốc bận)
        _state.DragPreview.IsValid.Should().BeTrue();            // 10:30 trống
    }

    [Fact]
    public void MagnetSnap_SanhCho_OGocVuongCap_NhaTheoNgonTay()
    {
        // Ca Sảnh chờ CẮT đặt gốc 11:00, nhưng lane cắt tại 11:00 đã bận (ca cắt khác toàn tiệm)
        // -> ô gốc vướng cap -> KHÔNG hút, nhả theo ngón tay để lễ tân xếp sang giờ khác.
        var dragged = ApptFull(_apptId, SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true);
        var otherCut = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true);
        Seed(dragged, otherCut);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 6);   // ngón tay 12:00

        _state.DragPreview!.StartTime.Should().Be(At(12, 0));   // KHÔNG hút về 11:00 (gốc vướng cap cắt)
        _state.DragPreview.IsValid.Should().BeTrue();           // 12:00 lane cắt trống
    }

    [Fact]
    public void MagnetSnap_CaDaCoTho_LuonTheoNgonTay()
    {
        // Ca đã có thợ Hoa lúc 10:00 -> kéo = Reschedule chủ đích, KHÔNG hút dù trong ±1 block.
        Seed(Appt(_apptId, HoaId, 10, 0));
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 3);   // 10:30, sát gốc

        _state.DragPreview!.StartTime.Should().Be(At(10, 30));   // theo ngón tay, không về 10:00
        _state.DragPreview.IsValid.Should().BeTrue();            // loại chính nó -> không tự-va-chạm
    }

    // ==========================================================
    // MAGNET SNAP — nơi THẢ khớp preview (OnDrop dùng chung ResolveEffectiveBlock)
    // ==========================================================

    [Fact]
    public async Task OnDrop_SanhCho_OGocTrong_GhiTheoGioGoc()
    {
        Seed(Appt(_apptId, SchedulerState.WartelisteStaffId, 10, 0));   // gốc 10:00
        SetupServiceSuccess();
        _sut.OnDragStart(_apptId);

        // Thả ở block 8 (13:00) xa gốc, ô gốc trống -> VẪN ghi theo GIỜ GỐC 10:00 (gán thợ, giữ giờ).
        // Ticket 08: OnDrop chỉ dựng phiếu chờ -> Bestätigen mới ghi DB.
        await _sut.OnDrop(_apptId, staffIndex: 0, block: 8);
        await _sut.ConfirmRescheduleAsync();

        _apptServiceMock.Verify(s => s.ReassignAndRescheduleAsync(
            _apptId, HoaId, At(10, 0), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnDrop_CaDaCoTho_GhiTheoNgonTay()
    {
        Seed(Appt(_apptId, HoaId, 10, 0));
        SetupServiceSuccess();
        _sut.OnDragStart(_apptId);

        await _sut.OnDrop(_apptId, staffIndex: 0, block: 3);   // 10:30
        await _sut.ConfirmRescheduleAsync();                   // Ticket 08: Bestätigen mới ghi DB

        _apptServiceMock.Verify(s => s.ReassignAndRescheduleAsync(
            _apptId, HoaId, At(10, 30), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ==========================================================
    // CAP TOÀN TIỆM — preview đồng bộ Server (mirror LUẬT 4/5/6 BookingEngine).
    // Ca kéo dùng thợ THẬT (HoaId) -> magnet TẮT, effectiveBlock = block ngón tay -> tách bạch phép thử cap.
    // Ca chặn để ở Sảnh chờ -> verify B: tải Warteliste VẪN được đếm vào pool.
    // ==========================================================

    [Fact]
    public void Cap_LaneCat_DaCoCaCatKhac_VienDo()
    {
        // Ca kéo = CẮT (đã có thợ Hoa); đã có 1 ca cắt khác ở 11:00 tại Sảnh chờ (verify đếm cả Warteliste).
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isCutting: true);
        var otherCut = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true);
        Seed(dragged, otherCut);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // 11:00, cột Hoa trống nhưng lane cắt toàn tiệm full=1

        _state.DragPreview!.StartTime.Should().Be(At(11, 0));
        _state.DragPreview.IsValid.Should().BeFalse();   // đỏ dù cột trống -> khớp server reject
    }

    [Fact]
    public void Cap_LaneCat_KhongCaCatKhac_VienXanh()
    {
        // Đối chứng per-staff: thân thợ đích (Hoa) RẢNH vì ca hóa chất 11:00 nằm ở CỘT KHÁC (Anna)
        // -> kéo ca cắt vào cột Hoa @11:00 vẫn hợp lệ (mỗi thợ 1 timeline riêng, không dùng chung lane).
        SeedTwoStaff();
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isCutting: true);
        var otherOnAnna = ApptFull(Guid.NewGuid(), AnnaId, 11, 0, 30, 0, 0, isChemical: true);
        Seed(dragged, otherOnAnna);
        _sut.OnDragStart(_apptId);

        // StaffColumns OrderBy Name -> [Anna(0), Hoa(1)]; kéo vào Hoa (index 1) @11:00 (block 4).
        _sut.OnPreviewMoved(staffIndex: 1, block: 4);

        _state.DragPreview!.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Cap_LaneHoaChat_DatTranSongSong_VienDo()
    {
        // Ca kéo = HÓA CHẤT cap song song 2; đã có 2 ca hóa chất ở 11:00 -> chạm trần.
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isChemical: true, maxParallel: 2);
        var chem1 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isChemical: true, maxParallel: 2);
        var chem2 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isChemical: true, maxParallel: 2);
        Seed(dragged, chem1, chem2);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);

        _state.DragPreview!.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Cap_PoolTho_PhaSayDayNguoi_VienDo()
    {
        // Ca kéo có pha sấy: service 30' + waiting 30' + styling 30' -> đặt block 4 (11:00) thì pha sấy rơi block 6 (12:00).
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 30, 30);
        // 3 ca (Sảnh chờ) chiếm trọn pool 3 thợ tại 12:00 (block 6) — không nằm cột Hoa nên không va chạm cột.
        var b1 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        var b2 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        var b3 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        Seed(dragged, b1, b2, b3);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // pha sấy đụng pool đầy tại block 6

        _state.DragPreview!.IsValid.Should().BeFalse();
    }

    // ==========================================================
    // CUSTOMER OVERLAP (Ticket 03B) — 1 khách không được 2 ca chồng giờ, kể cả KHÁC CỘT THỢ.
    // Mirror AppointmentService.HasCustomerOverlapAsync: quét state.Appointments toàn salon.
    // ==========================================================

    private static readonly Guid AnnaId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    // Thêm cột thợ thứ 2 (Anna) để dựng kịch bản trùng khách CHÉO CỘT (không phải va chạm cùng cột).
    private void SeedTwoStaff() => _state.AllStaff = new List<StaffDto>
    {
        new() { Id = HoaId, Name = "Hoa", Title = "Stylistin", IsCutting = true, IsChemical = true },
        new() { Id = AnnaId, Name = "Anna", Title = "Stylistin", IsCutting = true, IsChemical = true },
    };

    [Fact]
    public void CustomerOverlap_CungKhachChongGioKhacCot_VienDo()
    {
        // Khách X đã có ca ở cột Anna lúc 10:00–10:30. Kéo ca KHÁC của chính khách X (đang ở cột Anna)
        // sang cột Hoa cũng 10:00 -> cột Hoa trống nhưng TRÙNG KHÁCH -> đỏ (khớp server reject).
        SeedTwoStaff();
        var customerX = Guid.NewGuid();
        var dragged = Appt(_apptId, AnnaId, 9, 0) with { CustomerId = customerX };
        var otherOfSameCustomer = Appt(Guid.NewGuid(), AnnaId, 10, 0) with { CustomerId = customerX };
        Seed(dragged, otherOfSameCustomer);
        _sut.OnDragStart(_apptId);

        // StaffColumns OrderBy Name -> [Anna(0), Hoa(1)]; kéo vào Hoa (index 1) @10:00 (block 2).
        _sut.OnPreviewMoved(staffIndex: 1, block: 2);

        _state.DragPreview!.StaffId.Should().Be(HoaId);
        _state.DragPreview.StartTime.Should().Be(At(10, 0));
        _state.DragPreview.IsValid.Should().BeFalse();   // đỏ vì trùng lịch chính khách X
    }

    [Fact]
    public void CustomerOverlap_KhacKhachChongGioKhacCot_VienXanh()
    {
        // Đối chứng: ca kề 10:00 ở cột Anna là của KHÁCH KHÁC -> kéo ca sang Hoa @10:00 vẫn hợp lệ.
        SeedTwoStaff();
        var dragged = Appt(_apptId, AnnaId, 9, 0) with { CustomerId = Guid.NewGuid() };
        var otherCustomer = Appt(Guid.NewGuid(), AnnaId, 10, 0) with { CustomerId = Guid.NewGuid() };
        Seed(dragged, otherCustomer);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 1, block: 2);

        _state.DragPreview!.IsValid.Should().BeTrue();   // khác khách -> không chặn
    }

    [Fact]
    public async Task OnDrop_ViPhamCapToanTiem_ClientChanTha_KhongGhi()
    {
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isCutting: true);
        var otherCut = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true);
        Seed(dragged, otherCut);
        var before = _state.Appointments;
        _sut.OnDragStart(_apptId);

        await _sut.OnDrop(_apptId, staffIndex: 0, block: 4);   // ô đỏ (lane cắt full)

        VerifyNoBackendCall();                               // client tự chặn -> không round-trip
        _state.Appointments.Should().BeSameAs(before);       // không optimistic move, khối đứng yên
    }

    // ==========================================================
    // VALIDATION REASON (Ticket 03C) — preview mang ĐÚNG lý do reject (không còn bool trần).
    // Mỗi luật -> đúng một ValidationReason khớp chân lý Server (BookingEngine.ValidateSlot + 03B),
    // riêng StaffColumnBusy là client-only (Server chỉ đếm pool toàn tiệm).
    // ==========================================================

    [Fact]
    public void Reason_OTrong_TraVeValid()
    {
        Seed(Appt(_apptId, HoaId, 10, 0));
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 3);   // 10:30 trống hoàn toàn

        _state.DragPreview!.Reason.Should().Be(ValidationReason.Valid);
        _state.DragPreview.IsValid.Should().BeTrue();   // computed bool vẫn đồng bộ
    }

    [Fact]
    public void Reason_OGocBanCungCot_StaffColumnBusy()
    {
        // Ca đã có thợ Hoa; ô 10:30 trên CHÍNH cột Hoa đã có ca khách KHÁC -> lý do client-only StaffColumnBusy.
        var blocker = Appt(Guid.NewGuid(), HoaId, 10, 30) with { CustomerId = Guid.NewGuid() };
        var dragged = Appt(_apptId, HoaId, 9, 0) with { CustomerId = Guid.NewGuid() };
        Seed(dragged, blocker);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 3);   // 10:30 = ô blocker

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
        _state.DragPreview.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Reason_ThoDichBanCaCat_StaffColumnBusy()
    {
        // Per-staff: 1 ca cắt Sảnh chờ 11:00 được materialize lên CHÍNH thân thợ đích (Hoa hợp vai cắt)
        // -> thân Hoa bận block 4 -> kéo ca cắt vào Hoa @11:00 -> StaffColumnBusy (thay CuttingLaneFull cũ).
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isCutting: true);
        var otherCut = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true);
        Seed(dragged, otherCut);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // 11:00 -> thân Hoa đã bận vì ca cắt kia dồn lên

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
    }

    [Fact]
    public void Reason_KeoHoaChatLenThoKhongHoaChat_StaffNotCapable()
    {
        // Per-staff: cột đích là thợ CHỈ cắt (không hóa chất). Kéo ca HÓA CHẤT vào -> sai vai
        // -> StaffNotCapable (thay ChemicalLaneFull cũ; đây là chiều "năng lực" mới của model per-staff).
        _state.AllStaff = new List<StaffDto>
        {
            new() { Id = HoaId, Name = "Hoa", Title = "Stylistin", IsCutting = true, IsChemical = false },
        };
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isChemical: true, maxParallel: 2);
        Seed(dragged);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // kéo ca hóa chất lên thợ chỉ cắt

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffNotCapable);
    }

    [Fact]
    public void Reason_ThoDichBanPhaSay_StaffColumnBusy()
    {
        // Ca 3 pha (service 30' + waiting 30' + styling 30') đặt block 4 (11:00) -> pha sấy rơi block 6 (12:00).
        // Per-staff: 3 ca Sảnh chờ 12:00 dồn lên chính thân thợ đích (Hoa) -> pha sấy đụng thân bận -> StaffColumnBusy.
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 30, 30);
        var b1 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        var b2 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        var b3 = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 12, 0, 30, 0, 0);
        Seed(dragged, b1, b2, b3);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // pha sấy đụng thân thợ Hoa bận tại block 6

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
    }

    [Fact]
    public void Reason_TrungKhachKhacCot_CustomerDoubleBooked()
    {
        SeedTwoStaff();
        var customerX = Guid.NewGuid();
        var dragged = Appt(_apptId, AnnaId, 9, 0) with { CustomerId = customerX };
        var otherOfSameCustomer = Appt(Guid.NewGuid(), AnnaId, 10, 0) with { CustomerId = customerX };
        Seed(dragged, otherOfSameCustomer);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 1, block: 2);   // kéo sang Hoa @10:00 -> trùng lịch chính khách X

        _state.DragPreview!.Reason.Should().Be(ValidationReason.CustomerDoubleBooked);
    }

    // ==========================================================
    // PREVIEW NHẬN-PHA (Ticket 04A follow-up) — kéo ca ngắn vào pha Ủ (Warten) của ca hóa chất:
    // thợ RẢNH suốt pha Ủ (mirror BookingEngine) -> preview XANH + cờ IsNested (lưới vẽ thụt lề).
    // Đè vào pha Service (active thật) -> vẫn ĐỎ StaffColumnBusy, KHÔNG nested.
    // ==========================================================

    [Fact]
    public void PreviewNhanPha_LongVaoPhaU_XanhVaDanhDauNested()
    {
        // Host hóa chất 09:00: Service 09:00–09:30, Warten 09:30–10:30, Styling 10:30–11:00.
        var host = ApptFull(Guid.NewGuid(), HoaId, 9, 0, 30, 60, 30, isChemical: true, maxParallel: 2);
        // Ca kéo = cắt 30' đơn pha (đã có thợ Hoa -> magnet tắt, theo ngón tay).
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0);
        Seed(host, dragged);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 1);   // 09:30 = lọt gọn pha Ủ của host

        _state.DragPreview!.StartTime.Should().Be(At(9, 30));
        _state.DragPreview.Reason.Should().Be(ValidationReason.Valid);   // pha Ủ = thợ rảnh -> KHÔNG StaffColumnBusy
        _state.DragPreview.IsNested.Should().BeTrue();      // lưới sẽ vẽ thụt lề nổi trên băng Warten
    }

    [Fact]
    public void PreviewNhanPha_DeVaoPhaService_DoVaKhongNested()
    {
        var host = ApptFull(Guid.NewGuid(), HoaId, 9, 0, 30, 60, 30, isChemical: true, maxParallel: 2);
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0);
        Seed(host, dragged);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 0);   // 09:00 = chồng lên pha Service của host

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
        _state.DragPreview.IsNested.Should().BeFalse();
    }

    [Fact]
    public void Reason_KeoVeQuaKhu_PastCutoff()
    {
        // now = 14:00 -> cutoff block = BlockOf(14:00) = (14-9)*2 = 10. Kéo về block 2 (10:00) = đã trôi qua.
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(TestDate.ToDateTime(new TimeOnly(14, 0)));
        Seed(Appt(_apptId, HoaId, 15, 0));   // ca đã có thợ -> magnet tắt, theo ngón tay
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 2);   // 10:00 < cutoff 10

        _state.DragPreview!.Reason.Should().Be(ValidationReason.PastCutoff);
    }

    [Fact]
    public void Reason_TranGioDongCua_AfterClosingTime()
    {
        // Ca 60' kéo tới block 19 (18:30) -> kết thúc 19:30 > 19:00 đóng cửa.
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 60, 0, 0);
        Seed(dragged);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 19);

        _state.DragPreview!.Reason.Should().Be(ValidationReason.AfterClosingTime);
    }

    // ==========================================================
    // THỨ TỰ ƯU TIÊN (Ticket 03C, cập nhật per-staff) — khi ô vướng NHIỀU luật, Reason phải khớp
    // luật Server xét TRƯỚC: PastCutoff → AfterClosingTime → PER-STAFF (StaffNotCapable/StaffColumnBusy)
    // → CustomerDoubleBooked. (Model per-staff soi thân thợ đích TRƯỚC ràng buộc trùng khách.)
    // ==========================================================

    [Fact]
    public void Priority_StaffColumnBusy_TrumTrungKhach()
    {
        // Ô đích trên cột Hoa VỪA bận (ca khác cùng cột) VỪA trùng khách -> per-staff xét TRƯỚC -> StaffColumnBusy.
        var customerX = Guid.NewGuid();
        var dragged = Appt(_apptId, HoaId, 9, 0) with { CustomerId = customerX };
        var sameCustomerSameCol = Appt(Guid.NewGuid(), HoaId, 10, 0) with { CustomerId = customerX };
        Seed(dragged, sameCustomerSameCol);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 2);   // Hoa @10:00 = đúng ô của sameCustomerSameCol

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
    }

    [Fact]
    public void Priority_StaffColumnBusy_TrumTrungKhach_KhacCot()
    {
        // Đối chứng thứ tự: ô đích trên cột Hoa bận (ca cắt Sảnh chờ dồn lên Hoa) VỪA trùng khách chéo cột
        // -> per-staff (StaffColumnBusy) xét TRƯỚC CustomerDoubleBooked.
        var customerX = Guid.NewGuid();
        var dragged = ApptFull(_apptId, HoaId, 9, 0, 30, 0, 0, isCutting: true) with { CustomerId = customerX };
        var otherCutSameCustomer = ApptFull(Guid.NewGuid(), SchedulerState.WartelisteStaffId, 11, 0, 30, 0, 0, isCutting: true) with { CustomerId = customerX };
        Seed(dragged, otherCutSameCustomer);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 4);   // 11:00 -> thân Hoa bận + trùng khách X

        _state.DragPreview!.Reason.Should().Be(ValidationReason.StaffColumnBusy);
    }

    [Fact]
    public void Priority_PastCutoff_TrumMoiLuat()
    {
        // now = 14:00; ô 10:00 (quá khứ) đồng thời có ca khác cùng cột -> vẫn phải là PastCutoff (xét đầu tiên).
        _dateTimeMock.Setup(x => x.GetBerlinNow()).Returns(TestDate.ToDateTime(new TimeOnly(14, 0)));
        var blocker = Appt(Guid.NewGuid(), HoaId, 10, 0) with { CustomerId = Guid.NewGuid() };
        var dragged = Appt(_apptId, HoaId, 15, 0) with { CustomerId = Guid.NewGuid() };
        Seed(dragged, blocker);
        _sut.OnDragStart(_apptId);

        _sut.OnPreviewMoved(staffIndex: 0, block: 2);   // 10:00 < cutoff 10 & ô bận

        _state.DragPreview!.Reason.Should().Be(ValidationReason.PastCutoff);
    }

    // ==========================================================
    // TẠO WALK-IN (Ticket 10E) — CreateWalkinAsync: ghi DB -> optimistic add + broadcast; lỗi -> nêu lý do.
    // ==========================================================

    private static WalkinConfirmRequest WalkinReq(bool overlaps = false) => new(
        HoaId, "Hoa",
        At(11, 0),
        new WalkinPresetDto(Guid.NewGuid(), "Herrenschnitt", 30, 0, 15, 15, false, true, "35"),
        EffectiveServiceMinutes: 30,
        OverlapsActive: overlaps);

    [Fact]
    public async Task CreateWalkinAsync_Success_ThemLacQuanCardVaBroadcast()
    {
        _state.WalkinPresets = new List<WalkinPresetDto>();
        var newId = Guid.NewGuid();
        _bookingServiceMock
            .Setup(b => b.CreateWalkinBookingAsync(It.IsAny<CreateWalkinBookingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Success(newId));

        await _sut.CreateWalkinAsync(WalkinReq());

        // Card walk-in hiện ngay trên lưới (chưa đợi reload), đúng thợ + cờ walk-in + nguồn WalkIn.
        var added = _state.Appointments.Single(a => a.AppointmentId == newId);
        added.IsWalkIn.Should().BeTrue();
        added.BookingSource.Should().Be("WalkIn");
        added.StaffId.Should().Be(HoaId);
        added.StartTime.Should().Be(At(11, 0));
        _state.ErrorMessage.Should().BeNull();
        _state.WalkinDraft.Should().BeNull();   // popover đã đóng

        _clientProxyMock.Verify(p => p.SendCoreAsync(
                SchedulerHub.AppointmentsChanged,
                It.Is<object[]>(a => (string)a[0] == "2026-07-20"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateWalkinAsync_ServerTuChoi_NeuLyDo_KhongThemCard_KhongBroadcast()
    {
        _bookingServiceMock
            .Setup(b => b.CreateWalkinBookingAsync(It.IsAny<CreateWalkinBookingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Failure(AppointmentErrors.StaffNotCapable));

        await _sut.CreateWalkinAsync(WalkinReq());

        _state.Appointments.Should().BeEmpty();
        _state.ErrorMessage.Should().Be(AppointmentErrors.StaffNotCapable.Description);

        _clientProxyMock.Verify(p => p.SendCoreAsync(
            It.IsAny<string>(), It.IsAny<object[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
