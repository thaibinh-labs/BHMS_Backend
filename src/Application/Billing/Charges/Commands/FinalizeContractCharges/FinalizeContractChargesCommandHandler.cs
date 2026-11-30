using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeContractCharges;

public sealed class FinalizeContractChargesCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ISender sender
) : IRequestHandler<FinalizeContractChargesCommand, Result<PeriodChargesDto>>
{
    public async Task<Result<PeriodChargesDto>> Handle(
        FinalizeContractChargesCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.BillingPeriods.FindInPropertyAsync(
            request.PropertyId,
            request.BillingPeriodId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<PeriodChargesDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        if (period.Status != BillingPeriodStatus.Open)
        {
            return Result<PeriodChargesDto>.Failure(BillingPeriodErrors.Finalized());
        }
        if (
            await ChargeFinalizer.EarlierOpenPeriodAsync(context, period, cancellationToken) is
            { } open
        )
        {
            return Result<PeriodChargesDto>.Failure(ChargeFinalizer.PreviousOpen(open));
        }
        var done = await ChargeFinalizer.FinalizedContractsAsync(
            context,
            period.Id,
            cancellationToken
        );
        if (done.Contains(request.ContractId))
        {
            return Result<PeriodChargesDto>.Failure(
                ChargeFinalizer.Lifecycle(BillingMessages.ContractChargesFinalized)
            );
        }
        var inputs = await ChargeInputs.LoadAsync(context, period, cancellationToken);
        var subject = inputs.Subjects.SingleOrDefault(candidate =>
            candidate.Contract.ContractId == request.ContractId
        );
        if (subject?.Contract.ActualEndDate is not { } end || end > period.EndDate.AddDays(1))
        {
            return Result<PeriodChargesDto>.Failure(
                ChargeFinalizer.Lifecycle(BillingMessages.ContractNotEndedInPeriod)
            );
        }
        var result = inputs.Calculate(subject);
        if (result.Blockers.Count > 0)
        {
            return Result<PeriodChargesDto>.Failure(ChargeFinalizer.Blocked(result.Blockers.Count));
        }
        var count = ChargeFinalizer.Store(context, inputs, [(subject, result)]);
        audit.Change([BillingPeriodAuditDefinitions.ChargeCount.Change(null, count)]);
        await context.SaveChangesAsync(cancellationToken);
        return await sender.Send(
            new Queries.GetPeriodCharges.GetPeriodChargesQuery(request.PropertyId, period.Id),
            cancellationToken
        );
    }
}
