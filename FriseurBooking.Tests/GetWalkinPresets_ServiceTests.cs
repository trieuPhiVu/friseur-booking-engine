using FluentAssertions;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Entities;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;
using Moq;

namespace FriseurBooking.Tests;

/// <summary>
/// Ticket 10B — PublicCatalogService.GetWalkinPresetsAsync: Top-N preset walk-in theo đúng thứ tự repo
/// (GetAllAsync đã ORDER BY sortorder ASC), phân rã ĐÚNG từng pha, và ứng xử biên (repo lỗi / rỗng /
/// take vượt số lượng / take phi lý). KHÔNG query mới — chỉ Take + map.
/// </summary>
public class GetWalkinPresets_ServiceTests
{
    private readonly Mock<IHairServiceRepository> _hairRepoMock = new();
    private readonly PublicCatalogService _sut;

    public GetWalkinPresets_ServiceTests()
    {
        _sut = new PublicCatalogService(_hairRepoMock.Object);
    }

    // Dựng 1 dịch vụ hợp lệ qua factory (private ctor -> phải đi qua Create).
    private static HairService Service(
        string name, int sortOrder,
        int service = 30, int wait = 0, int style = 0, int buffer = 0,
        bool isChemical = false, bool isCutting = true, string? price = "25€")
        => HairService.Create(
            Guid.NewGuid(), "Herren", name, "All",
            service, wait, style, buffer,
            maxParallelSlots: 1, price, sortOrder, isChemical, isCutting).Value!;

    private void SetupRepo(params HairService[] services)
        => _hairRepoMock.Setup(r => r.GetAllAsync())
            .ReturnsAsync(Result<IReadOnlyList<HairService>>.Success(services));

    // ---------- (1) Trả đúng N đầu tiên, GIỮ NGUYÊN thứ tự repo (= sortorder) ----------
    [Fact]
    public async Task TraTopN_GiuThuTuRepo()
    {
        // Repo trả sẵn theo sortorder; service chỉ Take N đầu.
        SetupRepo(
            Service("A", 1), Service("B", 2), Service("C", 3),
            Service("D", 4), Service("E", 5));

        var result = await _sut.GetWalkinPresetsAsync(take: 3);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Select(p => p.Name).Should().ContainInOrder("A", "B", "C");
        result.Value.Should().HaveCount(3);
    }

    // ---------- (2) take mặc định = 8 ----------
    [Fact]
    public async Task TakeMacDinh_LayToiDa8()
    {
        var many = Enumerable.Range(1, 12)
            .Select(i => Service($"S{i}", i))
            .ToArray();
        SetupRepo(many);

        var result = await _sut.GetWalkinPresetsAsync();

        result.Value.Should().HaveCount(8);
    }

    // ---------- (3) take vượt số lượng -> trả HẾT, không ném ----------
    [Fact]
    public async Task TakeVuotSoLuong_TraHet()
    {
        SetupRepo(Service("A", 1), Service("B", 2));

        var result = await _sut.GetWalkinPresetsAsync(take: 8);

        result.Value.Should().HaveCount(2);
    }

    // ---------- (4) Phân rã ĐÚNG từng pha + tổng + cờ năng lực + giá ----------
    [Fact]
    public async Task PhanRaPha_DungTungTruong()
    {
        SetupRepo(Service("Dauerwelle", 1,
            service: 45, wait: 30, style: 15, buffer: 5,
            isChemical: true, isCutting: false, price: "60€"));

        var result = await _sut.GetWalkinPresetsAsync(take: 1);

        var preset = result.Value!.Single();
        preset.ServiceMinutes.Should().Be(45);
        preset.WaitingMinutes.Should().Be(30);
        preset.StylingMinutes.Should().Be(15);
        preset.BufferMinutes.Should().Be(5);
        preset.TotalMinutes.Should().Be(95);
        preset.IsChemical.Should().BeTrue();
        preset.IsCutting.Should().BeFalse();
        preset.DisplayPrice.Should().Be("60€");
    }

    // ---------- (5) Repo lỗi -> propagate Failure (không nuốt) ----------
    [Fact]
    public async Task RepoLoi_TraFailure()
    {
        _hairRepoMock.Setup(r => r.GetAllAsync())
            .ReturnsAsync(Result<IReadOnlyList<HairService>>.Failure(RepoErrors.QueryServicesError));

        var result = await _sut.GetWalkinPresetsAsync();

        result.IsFailure.Should().BeTrue();
        result.ErrorInfo.Should().Be(RepoErrors.QueryServicesError);
    }

    // ---------- (6) Repo rỗng -> Success danh sách rỗng ----------
    [Fact]
    public async Task RepoRong_TraRong()
    {
        SetupRepo();

        var result = await _sut.GetWalkinPresetsAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    // ---------- (7) take <= 0 -> rỗng (chặn đầu vào rác), không ném ----------
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task TakeKhongDuong_TraRong(int take)
    {
        SetupRepo(Service("A", 1), Service("B", 2));

        var result = await _sut.GetWalkinPresetsAsync(take);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }
}
