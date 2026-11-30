using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Assignments.Queries.GetContractServices;

public sealed class GetContractServicesQueryValidator : AbstractValidator<GetContractServicesQuery>
{
    public GetContractServicesQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Month)
            .Must(value => value is null || ServicePolicyVersion.TryParseMonth(value, out _))
            .WithMessage(_ => BillingMessages.MonthInvalid);
    }
}
