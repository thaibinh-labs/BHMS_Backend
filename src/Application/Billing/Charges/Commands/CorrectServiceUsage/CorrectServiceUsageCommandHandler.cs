using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges.Commands.CorrectServiceUsage;

public sealed class CorrectServiceUsageCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<CorrectServiceUsageCommand, Result<ServiceUsageDto>>
{
    public async Task<Result<ServiceUsageDto>> Handle(
        CorrectServiceUsageCommand request,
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
            return Result<ServiceUsageDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        var usage = await context.ServiceUsages.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.ServiceUsageId && candidate.BillingPeriodId == period.Id,
            cancellationToken
        );
        if (usage is null)
        {
            return Result<ServiceUsageDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.ServiceUsage,
                    request.ServiceUsageId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        if (
            period.Status != BillingPeriodStatus.Open
            || usage.Status != ReadingStatus.Official
            || await context.ContractChargeFinalizations.AnyAsync(
                mark => mark.BillingPeriodId == period.Id && mark.ContractId == usage.ContractId,
                cancellationToken
            )
        )
        {
            return Result<ServiceUsageDto>.Failure(ChargeErrors.UsageNotCorrectable());
        }
        var serviceCode = await context
            .Services.Where(service => service.Id == usage.ServiceId)
            .Select(service => service.Code)
            .SingleAsync(cancellationToken);

        var correction = usage.Correct(period, request.Quantity, request.Reason);
        // The old record stops being official before its correction takes its place.
        await context.SaveChangesAsync(cancellationToken);
        context.ServiceUsages.Add(correction);
        audit.Change([BillingPeriodAuditDefinitions.Service.Change(null, serviceCode.Value)]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceUsageDto>.Success(
            new(
                correction.Id,
                correction.ContractId,
                correction.ServiceId,
                correction.Quantity,
                ReadingStatus.Official.ToCanonicalValue(),
                correction.Reason
            )
        );
    }
}
