using FriseurBooking.Application.DTOs;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Domain.Errors;
using FriseurBooking.Domain.Results;
using Microsoft.AspNetCore.Components;

namespace FriseurBooking.LandingPage.Components.Pages;

public partial class LandingPage
{
    // 1. Đảm bảo có cái này để file HTML gọi CatalogService (hoặc dùng để chạy OnInitializedAsync)
    [Inject] protected IPublicCatalogService CatalogService { get; set; } = null!;

    // 2. Đảm bảo có biến này để khối @if (ServiceResult == null) ngoài HTML bắt trạng thái Loading/Error
    protected Result<IReadOnlyList<PublicServiceDto>>? ServiceResult;

    // 3. Đảm bảo có biến này để vòng lặp @foreach (var catName in UniqueCategories) vẽ ra các nút bấm Tab
    protected List<string> UniqueCategories = [];

    // 4. Đảm bảo có biến này để thuật toán kiểm tra Tab nào đang được chọn (Active) nhằm đổi màu nút bấm
    protected string ActiveCategory = "";

    // Danh sách service đã lọc theo Tab hiện tại (Dùng cái này thay cho hàm giúp tối ưu Re-render)
    protected List<PublicServiceDto> FilteredServices = [];

    // Biến trạng thái kiểm tra xem khách có bấm mở rộng bảng giá hay không
    protected bool IsAllServicesExpanded { get; set; } = false;

    // Hàm bổ trợ chuyển đổi trạng thái thu mở bảng giá
    protected void ToggleServicesExpand()
    {
        IsAllServicesExpanded = !IsAllServicesExpanded;
        StateHasChanged();
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            ServiceResult = await CatalogService.GetAvailableServicesAsync();

            // Sử dụng Pattern Matching chuẩn chỉnh của .NET 8 giống ông nè, rất sạch
            if (ServiceResult is { IsSuccess: true, Value: not null } && ServiceResult.Value.Any())
            {
                UniqueCategories = ServiceResult.Value.Select(x => x.CategoryName).Distinct().ToList();
                ActiveCategory = UniqueCategories.FirstOrDefault() ?? "";

                // Lọc dữ liệu lần đầu tiên khi vừa tải trang xong
                FilterServicesByActiveCategory();
            }
        }
        catch (Exception ex)
        {
            // Phòng hờ lỗi crash hệ thống nghiêm trọng chưa được xử lý ở tầng dưới
            ServiceResult = Result<IReadOnlyList<PublicServiceDto>>.Failure(RepoErrors.QueryServicesError);
        }
    }

    // Hàm này để gọi ngoài HTML: <button @onclick="() => SelectCategory(catName)">
    protected void SelectCategory(string categoryName)
    {
        if (ActiveCategory == categoryName) return;

        ActiveCategory = categoryName;
        IsAllServicesExpanded = false;
        FilterServicesByActiveCategory(); // Cập nhật lại danh sách hiển thị
        StateHasChanged();
    }

    private void FilterServicesByActiveCategory()
    {
        if (ServiceResult?.Value == null)
        {
            FilteredServices = [];
            return;
        }

        FilteredServices = ServiceResult.Value
            .Where(x => x.CategoryName == ActiveCategory)
            .ToList(); // Ép ra List cố định để vòng lặp @foreach ngoài UI chạy mượt nhất
    }
}