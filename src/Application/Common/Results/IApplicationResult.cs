namespace BHMS_Backend.Application.Common.Results;

public interface IApplicationResult
{
    bool IsSuccess { get; }
    bool IsFailure { get; }
    ApplicationError Error { get; }
}

public interface IApplicationResult<TSelf> : IApplicationResult
    where TSelf : IApplicationResult<TSelf>
{
    static abstract TSelf Failure(ApplicationError error);
}
