using FluentValidation;
using FluentValidation.AspNetCore;
using FriseurBooking.Application.Common.Interfaces;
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

// Cắm giắc IDbConnectionFactory vào hệ thống ở chế độ Singleton
builder.Services.AddSingleton<IDbConnectionFactory, DbConnectionFactory>();

// DI Repository and Services
builder.Services.AddScoped<IHairServiceRepository, HairServiceRepository>();
builder.Services.AddScoped<IAppointmentRepository, AppointmentRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<IStaffRepository, StaffRepository>();
builder.Services.AddScoped<IPublicCatalogService, PublicCatalogService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IStaffService, StaffService>();

// Dùng Singleton vì nó không giữ trạng thái, cả hệ thống xài chung cho nhẹ bộ nhớ
builder.Services.AddSingleton<IDateTimeProvider, DateTimeProvider>();

// Add Controllers
builder.Services.AddControllers();
builder.Services.AddValidatorsFromAssemblyContaining<GetAvailableSlotsRequestValidator>();
builder.Services.AddValidatorsFromAssemblyContaining<CreateBookingRequestValidator>();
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
