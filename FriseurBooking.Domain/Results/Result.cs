using FriseurBooking.Domain.Errors;

namespace FriseurBooking.Domain.Results;

public class Result
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public string Message { get; }
    public Error ErrorInfo { get; }

    protected Result(bool isSuccess, string message, Error error)
    {
        // Chặn trường hợp logic mâu thuẫn
        if (isSuccess && error != Error.None)
            throw new InvalidOperationException("Thành công không thể đi kèm lỗi.");
        if (!isSuccess && error == Error.None)
            throw new InvalidOperationException("Thất bại thì phải có lỗi cụ thể.");
        IsSuccess = isSuccess;
        Message = message;
        ErrorInfo = error;
    }
    protected Result(bool isSuccess, Error error) 
        : this(isSuccess, error.Description, error) // Gọi lại thằng trên
    {
    }
    public static Result Success()
    {
        return new Result(true, string.Empty, Error.None);
    }

    public static Result Failure(Error error)
    {
        return new Result(false, error.Description, error);
    }

    public static Result Failure(string message, Error error)
    {
        return new Result(false,  message, error);
    }
}

public class Result<T> : Result
{
    public IReadOnlyList<ValidationError> ValidationErrors { get; init; } = [];

    private Result(T? value, bool isSuccess, string message, Error error) : base(isSuccess, message, error)
    {
        Value = value;
    }
    // 🌟 2. Constructor bọc lót riêng cho Validation
    private Result(T? value, bool isSuccess, string message, Error error, IReadOnlyList<ValidationError> validationErrors) 
        : base(isSuccess, message, error)
    {
        Value = value;
        ValidationErrors = validationErrors;
    }
    protected Result(T? value, bool isSuccess, Error error) : base(isSuccess, error)
    {
        Value = value;
    }
    public T? Value { get; }
    
    public static Result<T> Success(T value)
    {
        return new Result<T>(value, true, string.Empty, Error.None);
    }

    public new static Result<T> Failure(Error error)
    {
        return new Result<T>(default, false, error.Description, error);
    }
    // Cho phép truyền message cụ thể từ fluentvalidation.
    public new static Result<T> Failure(string customMessage, Error error)
    {
        return new Result<T>(default, false, customMessage, error);
    }
    // 3. Hàm Factory chuyên trách bốc tách lỗi FluentValidation đổ lên Blazor
    public static Result<T> ValidationError(IReadOnlyList<ValidationError> validationErrors)
    {
        // Gom toàn bộ message của các trường lại làm message tổng cho Result nếu cần log nội bộ
        string summaryMessage = string.Join(" | ", validationErrors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
        
        return new Result<T>(
            value: default, 
            isSuccess: false, 
            message: summaryMessage, 
            error: Error.ValidationError, 
            validationErrors: validationErrors
        );
    }
}