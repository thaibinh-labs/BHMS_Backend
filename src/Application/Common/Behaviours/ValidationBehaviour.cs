using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Behaviours;

public sealed class ValidationBehaviour<TRequest, TResponse>(
    IEnumerable<IValidator<TRequest>> validators
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IApplicationResult<TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        var results = await Task.WhenAll(
            validators.Select(validator =>
                validator.ValidateAsync(new ValidationContext<TRequest>(request), cancellationToken)
            )
        );
        var failures = results.SelectMany(result => result.Errors).ToArray();
        if (failures.Length > 0)
        {
            var fields = failures
                .GroupBy(failure => failure.PropertyName)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray()
                );
            return TResponse.Failure(
                new ApplicationError(ApplicationErrorKind.Validation, fieldErrors: fields)
            );
        }
        return await next(cancellationToken);
    }
}
