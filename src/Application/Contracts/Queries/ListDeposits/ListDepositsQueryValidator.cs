using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Queries.ListDeposits;

public sealed class ListDepositsQueryValidator : AbstractValidator<ListDepositsQuery>
{
    public ListDepositsQueryValidator()
    {
        Include(new PageRequestValidator<ListDepositsQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Status)
            .Must(value =>
                value is null || DepositStatusExtensions.TryFromCanonicalValue(value, out _)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Method)
            .Must(value => value is null || DepositMethod.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.CollectedTo)
            .Must(
                (query, to) =>
                    query.CollectedFrom is null || to is null || to >= query.CollectedFrom
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
