namespace BHMS_Backend.Application.Common.Models;

public class Result
{
    internal Result(bool succeeded, IEnumerable<string> errors, string? errorCode)
    {
        Succeeded = succeeded;
        Errors = errors.ToArray();
        ErrorCode = errorCode;
    }

    public bool Succeeded { get; init; }

    public string[] Errors { get; init; }

    public string? ErrorCode { get; init; }

    public static Result Success()
    {
        return new Result(true, Array.Empty<string>(), null);
    }

    public static Result Failure(IEnumerable<string> errors)
    {
        return new Result(false, errors, null);
    }

    public static Result Failure(string errorCode, IEnumerable<string> errors)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        return new Result(false, errors, errorCode);
    }
}
