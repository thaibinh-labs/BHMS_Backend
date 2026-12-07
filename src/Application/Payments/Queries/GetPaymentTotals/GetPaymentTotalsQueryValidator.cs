namespace BHMS_Backend.Application.Payments.Queries.GetPaymentTotals;

public sealed class GetPaymentTotalsQueryValidator : AbstractValidator<GetPaymentTotalsQuery>
{
    public GetPaymentTotalsQueryValidator() =>
        Include(new PaymentFilterValidator<GetPaymentTotalsQuery>());
}
