using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts.Queries.SearchContracts;

public sealed class SearchContractsQueryValidator : AbstractValidator<SearchContractsQuery>
{
    public SearchContractsQueryValidator()
    {
        Include(new PageRequestValidator<SearchContractsQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Code)
            .Must(value => TextRules.FitsAfterTrimming(value, Contract.CodeMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value =>
                value is null || ContractStatusExtensions.TryFromCanonicalValue(value, out _)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.HolderName)
            .Must(value => TenantText.IsOptional(value, Tenant.FullNameMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.StartTo)
            .Must((query, to) => query.StartFrom is null || to is null || to >= query.StartFrom)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
