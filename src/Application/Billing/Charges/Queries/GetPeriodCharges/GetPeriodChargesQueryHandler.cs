using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Charges.Queries.GetPeriodCharges;

public sealed class GetPeriodChargesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPeriodChargesQuery, Result<PeriodChargesDto>>
{
    public async Task<Result<PeriodChargesDto>> Handle(
        GetPeriodChargesQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context
            .BillingPeriods.AsNoTracking()
            .FindInPropertyAsync(request.PropertyId, request.BillingPeriodId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result<PeriodChargesDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        var inputs = await ChargeInputs.LoadAsync(context, period, cancellationToken);
        return Result<PeriodChargesDto>.Success(
            await PeriodChargesBuilder.BuildAsync(context, inputs, cancellationToken)
        );
    }
}
