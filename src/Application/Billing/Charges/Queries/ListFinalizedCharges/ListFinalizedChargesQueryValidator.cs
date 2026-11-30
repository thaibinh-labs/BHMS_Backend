using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Charges.Queries.ListFinalizedCharges;

public sealed class ListFinalizedChargesQueryValidator
    : AbstractValidator<ListFinalizedChargesQuery>
{
    public ListFinalizedChargesQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .Must(
                (query, contractId) => contractId is not null || query.BillingPeriodId is not null
            )
            .WithMessage(_ => CommonMessages.ValueRequired);
    }
}
