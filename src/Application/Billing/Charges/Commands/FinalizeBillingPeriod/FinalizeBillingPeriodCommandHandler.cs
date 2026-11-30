using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeBillingPeriod;

public sealed class FinalizeBillingPeriodCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider,
    ISender sender
) : IRequestHandler<FinalizeBillingPeriodCommand, Result<PeriodChargesDto>>
{
    public async Task<Result<PeriodChargesDto>> Handle(
        FinalizeBillingPeriodCommand request,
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
        if (period.Version != request.Version)
        {
            return Result<PeriodChargesDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.BillingPeriodLifecycleConflict
                )
            );
        }
        if (period.Status != BillingPeriodStatus.Open)
        {
            return Result<PeriodChargesDto>.Failure(BillingPeriodErrors.Finalized());
        }
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        if (!period.HasEnded(today))
        {
            return Result<PeriodChargesDto>.Failure(ChargeFinalizer.NotEnded(period));
        }
        if (
            await ChargeFinalizer.EarlierOpenPeriodAsync(context, period, cancellationToken) is
            { } open
        )
        {
            return Result<PeriodChargesDto>.Failure(ChargeFinalizer.PreviousOpen(open));
        }

        var inputs = await ChargeInputs.LoadAsync(context, period, cancellationToken);
        var done = await ChargeFinalizer.FinalizedContractsAsync(
            context,
            period.Id,
            cancellationToken
        );
        var computed = inputs
            .Subjects.Where(subject => !done.Contains(subject.Contract.ContractId))
            .Select(subject => (Subject: subject, Result: inputs.Calculate(subject)))
            .ToList();
        var blockers = computed.Sum(item => item.Result.Blockers.Count);
        if (blockers > 0)
        {
            return Result<PeriodChargesDto>.Failure(ChargeFinalizer.Blocked(blockers));
        }
        var count = ChargeFinalizer.Store(context, inputs, computed);
        if (period.Finalize(today) != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<PeriodChargesDto>.Failure(BillingPeriodErrors.Finalized());
        }
        context.SetOriginalVersion(period, request.Version);
        audit.Change([BillingPeriodAuditDefinitions.ChargeCount.Change(null, count)]);
        await context.SaveChangesAsync(cancellationToken);
        return await sender.Send(
            new Queries.GetPeriodCharges.GetPeriodChargesQuery(request.PropertyId, period.Id),
            cancellationToken
        );
    }
}
