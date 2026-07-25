using System.Security.Claims;
using FluentValidation;
using FriseurBooking.Application.Common.Auth;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Infrastructure.Repositories;
using FriseurBooking.LandingPage.Client.Pages;
using FriseurBooking.LandingPage.Components;
using FriseurBooking.LandingPage.Components.Auth;
using FriseurBooking.LandingPage.Components.Booking;
using FriseurBooking.LandingPage.Components.Scheduler;
using FriseurBooking.LandingPage.Hubs;
using FriseurBooking.LandingPage.States;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// =========================================================================
// 1. CẤU HÌNH BLAZOR COMPONENTS
// =========================================================================
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

// =========================================================================
// 2. TẦNG HẠ TẦNG (INFRASTRUCTURE) & DATABASE
// =========================================================================
// Cắm giắc IDbConnectionFactory vào hệ thống ở chế độ Singleton (Cả app xài chung 1 nhà máy)
builder.Services.AddSingleton<IDbConnectionFactory, DbConnectionFactory>();

// Dùng Singleton vì nó không giữ trạng thái, cả hệ thống xài chung cho nhẹ bộ nhớ
builder.Services.AddSingleton<IDateTimeProvider, DateTimeProvider>();

// =========================================================================
// 3. TẦNG DỮ LIỆU (REPOSITORIES) - Mỗi request sinh ra một bản sao riêng
// =========================================================================
builder.Services.AddScoped<IHairServiceRepository, HairServiceRepository>();
builder.Services.AddScoped<IAppointmentRepository, AppointmentRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<IStaffRepository, StaffRepository>();

// =========================================================================
// 4. TẦNG NGHIỆP VỤ (APPLICATION SERVICES)
// =========================================================================
builder.Services.AddScoped<IPublicCatalogService, PublicCatalogService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IStaffService, StaffService>();

// =========================================================================
// 5. THƯ VIỆN VALIDATION (FLUENT VALIDATION)
// =========================================================================
// 1. Quét và tự động đăng ký tất cả Validator thuộc phía Backend Service
builder.Services.AddValidatorsFromAssemblyContaining<CreateBookingRequestValidator>();

// 2. Quét và tự động đăng ký tất cả Validator thuộc phía Blazor UI (LandingPage)
builder.Services.AddValidatorsFromAssemblyContaining<BookingStateValidator>();
// =========================================================================
// 6. QUẢN LÝ TRẠNG THÁI UI (BLAZOR STATE CONTAINER & COORDINATOR)
// Bắt buộc phải là Scoped để bảo toàn dữ liệu theo từng phiên của mỗi người khách
// =========================================================================
builder.Services.AddScoped<BookingState>();
builder.Services.AddScoped<BookingCoordinator>();

// Live Scheduler (màn điều phối): kho trạng thái + coordinator theo từng circuit lễ tân
builder.Services.AddScoped<SchedulerState>();
builder.Services.AddScoped<SchedulerCoordinator>();

// =========================================================================
// 7. SIGNALR — kênh đẩy trực tiếp cho Live Scheduler
// =========================================================================
builder.Services.AddSignalR();

// =========================================================================
// 8. AUTH — CỔNG ĐĂNG NHẬP QUẦY (Ticket 11B)
// =========================================================================
// Cookie auth THUẦN (không kéo cả ASP.NET Identity cho v1). 1 passcode chung cho iPad lễ tân.
// LoginPath khớp trang /login; cookie sống 1 ca làm việc, trượt hạn khi còn thao tác.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "SalonAuth";
        options.LoginPath = "/login";
        options.LogoutPath = "/auth/logout";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();

// Bơm AuthenticationState xuống component: nuôi [Authorize] + AuthorizeRouteView + CircuitCurrentUser.
builder.Services.AddCascadingAuthenticationState();

// Kiểm mã quầy: đọc passcode từ config Auth:CounterPasscode (override env Auth__CounterPasscode).
builder.Services.AddSingleton(new CounterPasscodeVerifier(
    builder.Configuration["Auth:CounterPasscode"]));

// Actor cho ActivityLog: đọc danh tính từ AuthenticationStateProvider của CIRCUIT (xem CircuitCurrentUser).
builder.Services.AddScoped<ICurrentUser, CircuitCurrentUser>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

// (Ticket 11B) Xác thực TRƯỚC uỷ quyền, cả hai TRƯỚC antiforgery + endpoints.
app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

// Map hub SignalR của Live Scheduler (client SchedulerPage nối tới đây để nhận tín hiệu ca đổi).
// (Ticket 11B) Hub KHÔNG [Authorize]: kết nối tự-nối từ circuit InteractiveServer không mang cookie
// trình duyệt, mà hub chỉ ping 1 chuỗi ngày (không PII) -> khoá TRANG /scheduler là đủ. Bảo mật hub = follow-up.
app.MapHub<SchedulerHub>(SchedulerHub.Route);

// (Ticket 11B) Endpoint đăng nhập/đăng xuất — set/clear cookie trong 1 HTTP response THẬT (component
// interactive không tự ghi cookie được). DisableAntiforgery: form login đơn giản, passcode là bí mật.
app.MapPost("/auth/login", async (HttpContext http, CounterPasscodeVerifier verifier,
    [FromForm] string passcode, [FromForm] string? returnUrl) =>
{
    if (!verifier.Verify(passcode))
        return Results.Redirect("/login?error=1");

    // Login CHUNG: chưa mang tên thật -> claim Name = "Empfang" (RBAC sau này trả tên thợ vào đây).
    var claims = new[] { new Claim(ClaimTypes.Name, "Empfang") };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });

    return Results.Redirect(SafeLocalRedirect(returnUrl));
}).DisableAntiforgery();

app.MapPost("/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(FriseurBooking.LandingPage.Client._Imports).Assembly);

// Chỉ cho redirect NỘI BỘ (chống open-redirect): returnUrl phải là path tương đối bắt đầu bằng 1 dấu "/".
static string SafeLocalRedirect(string? returnUrl)
    => !string.IsNullOrEmpty(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//")
        ? returnUrl
        : "/scheduler";

app.Run();