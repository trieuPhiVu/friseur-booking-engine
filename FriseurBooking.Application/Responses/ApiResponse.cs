using FriseurBooking.Application.Errors;

namespace FriseurBooking.Application.Responses;

public class ApiResponse
{
    public bool IsSuccess { get; init; }
    public List<Error> Errors { get; init; } = new List<Error>();
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    public static ApiResponse Success()
        => new() { IsSuccess = true };

    public static ApiResponse Failure(Error error)
        => new() { IsSuccess = false, Errors = new List<Error> { error } };

    public static ApiResponse Failure(IEnumerable<Error> errors)
        => new() { IsSuccess = false, Errors = errors.ToList() };
}

public class ApiResponse<T> : ApiResponse
{
    public T? Data { get; init; }

    public static ApiResponse<T> Success(T data)
        => new() { IsSuccess = true, Data = data };

    public new static ApiResponse<T> Failure(Error error)
        => new() { IsSuccess = false, Errors = new List<Error> { error } };

    public new static ApiResponse<T> Failure(IEnumerable<Error> errors)
        => new() { IsSuccess = false, Errors = errors.ToList() };
}