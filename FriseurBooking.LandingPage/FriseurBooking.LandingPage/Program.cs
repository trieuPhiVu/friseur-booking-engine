using FluentValidation;
using FriseurBooking.Application.Common.Interfaces;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Infrastructure.Repositories;
using FriseurBooking.LandingPage.Client.Pages;
using FriseurBooking.LandingPage.Components;
using FriseurBooking.LandingPage.Components.Booking;
using FriseurBooking.LandingPage.Components.Scheduler;
using FriseurBooking.LandingPage.Hubs;
using FriseurBooking.LandingPage.States;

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
app.UseAntiforgery();

// Map hub SignalR của Live Scheduler (client SchedulerPage nối tới đây để nhận tín hiệu ca đổi)
app.MapHub<SchedulerHub>(SchedulerHub.Route);

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(FriseurBooking.LandingPage.Client._Imports).Assembly);

app.Run();