namespace BHMS_Backend.Application.Payments.Queries.GetDebtTotals;

public sealed class GetDebtTotalsQueryValidator : AbstractValidator<GetDebtTotalsQuery>
{
    public GetDebtTotalsQueryValidator() => Include(new DebtFilterValidator<GetDebtTotalsQuery>());
}
