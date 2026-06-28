namespace FriseurBooking.Application.DTOs;

public class PublicServiceDto
{
    public Guid Id { get; init; }
    public string CategoryName { get; init; } = null!;
    public string Name { get; init; } = null!;
    public string HairLength { get; init; } = null!;
    public string? DisplayPrice { get; init; }
    public int TotalDurationMinutes { get; init; }
}