using FluentValidation;
using FluentValidation.AspNetCore;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.Application.Services;
using FriseurBooking.Domain.Interfaces;
using FriseurBooking.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Ép mọi URL Route trong hệ thống phải tự động viết thường (lowercase)
builder.Services.Configure<RouteOptions>(options => options.LowercaseUrls = true);

// Get ConnectionString from appsettings.json
var connectionString = builder.Configuration.GetConnectionString("PostgresConnection")
                       ?? throw new InvalidOperationException("Chưa cấu hình PostgresConnection trong appsettings.json");
// DI Repository and Services
builder.Services.AddScoped<IHairServiceRepository>(provider=> new HairServiceRepository(connectionString));
builder.Services.AddScoped<IPublicCatalogService, PublicCatalogService>();
builder.Services.AddScoped<IBookingService, BookingService>();

// Dùng Singleton vì nó không giữ trạng thái, cả hệ thống xài chung cho nhẹ bộ nhớ
builder.Services.AddSingleton<IDateTimeProvider, DateTimeProvider>();

// Add Controllers
builder.Services.AddControllers();
builder.Services.AddValidatorsFromAssemblyContaining<GetAvailableSlotsRequestValidator>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.MapControllers();
app.Run();
