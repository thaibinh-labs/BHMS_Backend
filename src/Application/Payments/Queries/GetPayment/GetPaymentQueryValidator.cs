using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Payments.Queries.GetPayment;

public sealed class GetPaymentQueryValidator : AbstractValidator<GetPaymentQuery>
{
    public GetPaymentQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.PaymentId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
