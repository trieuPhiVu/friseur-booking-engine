using FluentAssertions;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;

namespace FriseurBooking.Tests;

// Test tầng Service "Đại sứ múi giờ": xoáy vào quy đổi biên độ ngày Berlin -> UTC,
// gác cổng hiệu năng, và bọc lót Result Pattern khi gọi xuống Repository.
public class AppointmentServiceTests_GetDailyTimeline
{
    private readonly Mock<IAppointmentRepository> _appointmentRepoMock;
    private readonly Mock<IHairServiceRepository> _hairServiceRepoMock;
    private readonly Mock<IStaffRepository> _staffRepoMock;
    private readonly Mock<ICustomerRepository> _customerRepoMock;
    private readonly Mock<IDbConnectionFactory> _connectionFactoryMock;
    private readonly Mock<IDateTimeProvider> _dateTimeMock;
    private readonly IAppointmentService _sut;

    public AppointmentServiceTests_GetDailyTimeline()
    {
        _appointmentRepoMock = new Mock<IAppointmentRepository>();
        _hairServiceRepoMock = new Mock<IHairServiceRepository>();
        _staffRepoMock = new Mock<IStaffRepository>();
        _customerRepoMock = new Mock<ICustomerRepository>();
        _connectionFactoryMock = new Mock<IDbConnectionFactory>();
        _dateTimeMock = new Mock<IDateTimeProvider>();

        // Cấp múi giờ Đức thật để Service tự quy đổi DST chuẩn (đồng bộ VPS Hetzner)
        _dateTimeMock
            .Setup(x => x.BerlinTimeZone)
            .Returns(TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

        _sut = new AppointmentService(
            _appointmentRepoMock.Object,
            _hairServiceRepoMock.Object,
            _staffRepoMock.Object,
            _customerRepoMock.Object,
            _connectionFactoryMock.Object,
            _dateTimeMock.Object);
    }

    // Helper: mock Repo trả về Success kèm 1 callback bắt lại biên độ UTC mà Service truyền xuống.
    private (List<AppointmentTimelineDto> payload, Func<DateTimeOffset> getStart, Func<DateTimeOffset> getEnd)
        SetupRepoSuccessCapturing()
    {
        var payload = new List<AppointmentTimelineDto>();
        DateTimeOffset capturedStart = default, capturedEnd = default;

        _appointmentRepoMock
            .Setup(r => r.GetTimelineAppointmentsAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .Callback<DateTimeOffset, DateTimeOffset, CancellationToken>((s, e, _) =>
            {
                capturedStart = s;
                capturedEnd = e;
            })
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimelineDto>>.Success(payload));

        return (payload, () => capturedStart, () => capturedEnd);
    }

    // ==========================================================
    // 🟢 PHẦN 1: HAPPY PATH & RESULT MAPPING
    // ==========================================================

    [Fact]
    public async Task GetDailyTimeline_WhenRepoSucceeds_ShouldReturnSamePayload()
    {
        // Arrange
        var (payload, _, _) = SetupRepoSuccessCapturing();
        payload.Add(new AppointmentTimelineDto { AppointmentId = Guid.NewGuid(), StaffName = "Anh Chủ" });

        // Act
        var result = await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(payload);
        result.Value!.Should().ContainSingle();
    }

    [Fact]
    public async Task GetDailyTimeline_WhenRepoReturnsNullValue_ShouldReturnEmptyListNotNull()
    {
        // Arrange: Repo báo Success nhưng Value null -> Service phải bọc thành list rỗng an toàn cho UI
        _appointmentRepoMock
            .Setup(r => r.GetTimelineAppointmentsAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimelineDto>>.Success(null!));

        // Act
        var result = await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull().And.BeEmpty();
    }

    // ==========================================================
    // 🕐 PHẦN 2: BOUNDARY ANALYSIS - QUY ĐỔI MÚI GIỜ BERLIN -> UTC
    // ==========================================================

    [Fact]
    public async Task GetDailyTimeline_InSummer_ShouldConvertBerlinDayBoundariesToUtcMinus2()
    {
        // Arrange: 15/07 là giờ mùa hè Đức (CEST, UTC+2)
        var (_, getStart, getEnd) = SetupRepoSuccessCapturing();

        // Act
        await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        // Assert: Berlin 00:00 -> 22:00 UTC hôm trước; Berlin 23:59:59.9999999 -> 21:59:59.9999999 UTC cùng ngày
        getStart().Should().Be(new DateTimeOffset(2026, 7, 14, 22, 0, 0, TimeSpan.Zero));
        getEnd().Should().Be(
            new DateTimeOffset(2026, 7, 15, 21, 59, 59, TimeSpan.Zero).AddTicks(9_999_999));
    }

    [Fact]
    public async Task GetDailyTimeline_InWinter_ShouldConvertBerlinDayBoundariesToUtcMinus1()
    {
        // Arrange: 15/01 là giờ mùa đông Đức (CET, UTC+1)
        var (_, getStart, getEnd) = SetupRepoSuccessCapturing();

        // Act
        await _sut.GetDailyTimelineAsync(new DateOnly(2026, 1, 15), CancellationToken.None);

        // Assert: Berlin 00:00 -> 23:00 UTC hôm trước; Berlin cuối ngày -> 22:59:59.9999999 UTC cùng ngày
        getStart().Should().Be(new DateTimeOffset(2026, 1, 14, 23, 0, 0, TimeSpan.Zero));
        getEnd().Should().Be(
            new DateTimeOffset(2026, 1, 15, 22, 59, 59, TimeSpan.Zero).AddTicks(9_999_999));
    }

    [Fact]
    public async Task GetDailyTimeline_ShouldCaptureLastFractionalSecond_NotDropTo59Flat()
    {
        // Chốt chặn tinh chỉnh #1: mốc cuối ngày phải là .9999999 (TimeOnly.MaxValue),
        // KHÔNG được rơi về 23:59:59 tròn -> nếu ai đó sửa lùi, test này sẽ đỏ ngay.
        var (_, _, getEnd) = SetupRepoSuccessCapturing();

        await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        getEnd().TimeOfDay.Ticks.Should().Be(new TimeOnly(21, 59, 59).Add(TimeSpan.FromTicks(9_999_999)).Ticks);
    }

    [Fact]
    public async Task GetDailyTimeline_ShouldForwardCancellationTokenToRepository()
    {
        // Arrange
        var (_, _, _) = SetupRepoSuccessCapturing();
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), cts.Token);

        // Assert: token phải xuyên xuống tận Repo để hủy query khi client ngắt kết nối
        _appointmentRepoMock.Verify(r => r.GetTimelineAppointmentsAsync(
            It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), cts.Token), Times.Once);
    }

    // ==========================================================
    // 🚧 PHẦN 3: PERFORMANCE GUARD
    // ==========================================================

    [Fact]
    public async Task GetDailyTimeline_ForSingleDay_ShouldNeverTripPerformanceGuard()
    {
        // Daily cố định 1 ngày (< 7 ngày) -> guard không bao giờ chặn, phải chạy xuống Repo bình thường
        var (_, _, _) = SetupRepoSuccessCapturing();

        var result = await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.ErrorInfo.Should().NotBe(ServiceErrors.TimelineRangeTooLarge);
        _appointmentRepoMock.Verify(r => r.GetTimelineAppointmentsAsync(
            It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ==========================================================
    // 🔴 PHẦN 4: BỌC LÓT LỖI (RESULT PATTERN & DEFENSIVE CATCH)
    // ==========================================================

    [Fact]
    public async Task GetDailyTimeline_WhenRepoFails_ShouldReturnServiceTimelineFetchFailed()
    {
        // Arrange: Repo trả Failure -> Service phải nâng lên mã lỗi tầng Service
        _appointmentRepoMock
            .Setup(r => r.GetTimelineAppointmentsAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<AppointmentTimelineDto>>.Failure(
                RepoErrors.TimelineAppointmentsFetchFailed));

        // Act
        var result = await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(ServiceErrors.TimelineFetchFailed);
        result.Value.Should().BeNull();
    }

    [Fact]
    public async Task GetDailyTimeline_WhenRepoThrows_ShouldCatchAndReturnTimelineFetchFailed()
    {
        // Arrange: Repo nổ exception bất ngờ (mất mạng giữa chừng...) -> catch phòng thủ gói vào Result
        _appointmentRepoMock
            .Setup(r => r.GetTimelineAppointmentsAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB sập giữa chừng"));

        // Act
        var result = await _sut.GetDailyTimelineAsync(new DateOnly(2026, 7, 15), CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(ServiceErrors.TimelineFetchFailed);
        result.Message.Should().Contain("DB sập giữa chừng");
    }
}
