namespace BHMS_Backend.Application.Common.Results;

public sealed class Result : IApplicationResult<Result>
{
    private readonly ApplicationError? _error;

    private Result(ApplicationError? error) => _error = error;

    public bool IsSuccess => _error is null;
    public bool IsFailure => !IsSuccess;
    public ApplicationError Error =>
        _error ?? throw new InvalidOperationException("A successful result has no error.");

    public static Result Success() => new(null);

    public static Result Failure(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(error);
    }
}

public sealed class Result<T> : IApplicationResult<Result<T>>
{
    private readonly T? _value;
    private readonly ApplicationError? _error;

    private Result(T? value, ApplicationError? error)
    {
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _error is null;
    public bool IsFailure => !IsSuccess;
    public T Value =>
        IsSuccess ? _value! : throw new InvalidOperationException("A failed result has no value.");
    public ApplicationError Error =>
        _error ?? throw new InvalidOperationException("A successful result has no error.");

    public static Result<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value, null);
    }

    public static Result<T> Failure(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(default, error);
    }
}
