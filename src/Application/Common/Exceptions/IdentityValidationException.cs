using FluentValidation.Results;

namespace BHMS_Backend.Application.Common.Exceptions;

public sealed class IdentityValidationException(IEnumerable<ValidationFailure> failures, bool isCredentialFailure)
    : ValidationException(failures)
{
    public bool IsCredentialFailure { get; } = isCredentialFailure;
}
