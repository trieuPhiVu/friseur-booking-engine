namespace FriseurBooking.Domain.Results;

public record ValidationError(string PropertyName, string ErrorMessage);