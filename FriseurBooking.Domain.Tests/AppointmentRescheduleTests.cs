using FluentAssertions;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Errors;

namespace FriseurBooking.Domain.Tests;

// Test hành vi Domain phục vụ kéo-thả Live Scheduler: Reschedule (tịnh tiến/gác cổng),
// AssignStaff (guard trạng thái), Restore (rehydrate), và chuẩn hóa UTC tròn phút.
public class AppointmentRescheduleTests
{
    // Helper dựng 1 ca qua Restore để chủ động Id/times/status (né việc CreateNew tự nặn Id/Token mới)
    private static Appointment BuildAppointment(
        DateTime start, DateTime serviceEnd, DateTime waitingEnd, DateTime endTime,
        Guid? staffId = null, string status = "Confirmed", string token = "tok-abc",
        DateTime? createdAt = null, Guid? id = null)
        => Appointment.Restore(
            id: id ?? Guid.NewGuid(),
            customerId: Guid.NewGuid(),
            serviceId: Guid.NewGuid(),
            staffId: staffId ?? Guid.Empty,
            token: token,
            startTime: start, serviceEnd: serviceEnd, waitingEnd: waitingEnd, endTime: endTime,
            priceAtBooking: "35", status: status, isWalkIn: false, notesFromCustomer: null,
            createdAt: createdAt ?? new DateTime(2026, 7, 1, 8, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Reschedule_TinhTienMocMoi_GiuNguyenDoDaiTungPha()
    {
        // Arrange: ca 3-Phase gốc — Service 30p, Waiting 60p, Styling 30p
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(90), start.AddMinutes(120));

        var newStart = new DateTime(2026, 7, 20, 11, 0, 0, DateTimeKind.Utc);

        // Act
        var result = appt.Reschedule(newStart);

        // Assert
        result.IsSuccess.Should().BeTrue();
        appt.StartTime.Should().Be(newStart);
        appt.ServiceEnd.Should().Be(newStart.AddMinutes(30));
        appt.WaitingEnd.Should().Be(newStart.AddMinutes(90));
        appt.EndTime.Should().Be(newStart.AddMinutes(120));

        // Độ dài từng pha bảo toàn nguyên khối
        (appt.ServiceEnd - appt.StartTime).Should().Be(TimeSpan.FromMinutes(30));
        (appt.WaitingEnd - appt.ServiceEnd).Should().Be(TimeSpan.FromMinutes(60));
        (appt.EndTime - appt.WaitingEnd).Should().Be(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Reschedule_KhiCaKhongConfirmed_ThiChanVaGiuNguyenGio()
    {
        // Arrange: ca đã Cancelled không được xếp lại lịch
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(30), start.AddMinutes(45),
            status: "Cancelled");

        // Act
        var result = appt.Reschedule(new DateTime(2026, 7, 20, 11, 0, 0, DateTimeKind.Utc));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.InvalidStatusTransition);
        appt.StartTime.Should().Be(start); // giờ không đổi
    }

    [Fact]
    public void Reschedule_OverloadDayDu_KhiThuTuPhaSai_ThiTraInvalidTimeline()
    {
        // Arrange
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(90), start.AddMinutes(120));

        // Act: start > serviceEnd (thứ tự dải băng sai)
        var result = appt.Reschedule(
            startTime: new DateTime(2026, 7, 20, 10, 0, 0, DateTimeKind.Utc),
            serviceEnd: new DateTime(2026, 7, 20, 9, 0, 0, DateTimeKind.Utc),
            waitingEnd: new DateTime(2026, 7, 20, 11, 0, 0, DateTimeKind.Utc),
            endTime: new DateTime(2026, 7, 20, 12, 0, 0, DateTimeKind.Utc));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.InvalidTimeline);
    }

    [Fact]
    public void EnsureNormalizedUtc_GotSachGiay_VaDongNhanUtc()
    {
        // Arrange: mốc Unspecified có lẻ giây -> phải bị gọt về tròn phút và gắn Kind=Utc
        var startWithSeconds = new DateTime(2026, 7, 20, 8, 0, 45, DateTimeKind.Unspecified);
        var appt = BuildAppointment(
            startWithSeconds,
            startWithSeconds.AddMinutes(30),
            startWithSeconds.AddMinutes(30),
            startWithSeconds.AddMinutes(45));

        // Assert
        appt.StartTime.Kind.Should().Be(DateTimeKind.Utc);
        appt.StartTime.Second.Should().Be(0);
        appt.StartTime.Should().Be(new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void AssignStaff_KhiConfirmed_ThiGanThoThanhCong()
    {
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(30), start.AddMinutes(45));
        var staffId = Guid.NewGuid();

        var result = appt.AssignStaff(staffId);

        result.IsSuccess.Should().BeTrue();
        appt.StaffId.Should().Be(staffId);
    }

    [Fact]
    public void AssignStaff_KhiGuidEmpty_ThiChanInvalidStaffId()
    {
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(30), start.AddMinutes(45));

        var result = appt.AssignStaff(Guid.Empty);

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(StaffErrors.InvalidStaffId);
    }

    [Fact]
    public void AssignStaff_KhiCaKhongConfirmed_ThiChanInvalidStatusTransition()
    {
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);
        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(30), start.AddMinutes(45),
            status: "NoShow");

        var result = appt.AssignStaff(Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(AppointmentErrors.InvalidStatusTransition);
    }

    [Fact]
    public void Restore_GiuNguyenId_Token_CreatedAt_Goc()
    {
        var id = Guid.NewGuid();
        var created = new DateTime(2026, 6, 15, 9, 30, 0, DateTimeKind.Utc);
        var start = new DateTime(2026, 7, 20, 8, 0, 0, DateTimeKind.Utc);

        var appt = BuildAppointment(start, start.AddMinutes(30), start.AddMinutes(30), start.AddMinutes(45),
            token: "secure-token-xyz", createdAt: created, id: id);

        appt.Id.Should().Be(id);
        appt.Token.Should().Be("secure-token-xyz");
        appt.CreatedAt.Should().Be(created);
    }
}