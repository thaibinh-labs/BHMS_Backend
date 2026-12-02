using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Contracts;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges.Commands.RecordServiceUsage;

public sealed class RecordServiceUsageCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<RecordServiceUsageCommand, Result<ServiceUsageDto>>
{
    public async Task<Result<ServiceUsageDto>> Handle(
        RecordServiceUsageCommand request,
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
        if (
            await context.ContractChargeFinalizations.AnyAsync(
                mark => mark.BillingPeriodId == period.Id && mark.ContractId == request.ContractId,
                cancellationToken
            )
        )
        {
            return Result<ServiceUsageDto>.Failure(ChargeErrors.UsageNotCorrectable());
        }
        if (period.Status != BillingPeriodStatus.Open)
        {
            return Result<ServiceUsageDto>.Failure(BillingPeriodErrors.Finalized());
        }
        var contract = await context
            .Contracts.AsNoTracking()
            .FindInPropertyAsync(request.PropertyId, request.ContractId, cancellationToken);
        if (contract.IsFailure)
        {
            return Result<ServiceUsageDto>.Failure(contract.Error);
        }
        var loadedService = await context.Services.FindServiceAsync(
            request.PropertyId,
            request.ServiceId,
            cancellationToken
        );
        if (loadedService.IsFailure)
        {
            return Result<ServiceUsageDto>.Failure(loadedService.Error);
        }
        var service = loadedService.Value;
        if (service.Category != ServiceCategory.Other)
        {
            return Result<ServiceUsageDto>.Failure(ChargeErrors.UsageServiceInvalid());
        }
        if (
            await context.ServiceUsages.AnyAsync(
                usage =>
                    usage.BillingPeriodId == period.Id
                    && usage.ContractId == request.ContractId
                    && usage.ServiceId == request.ServiceId
                    && usage.Status == ReadingStatus.Official,
                cancellationToken
            )
        )
        {
            return Result<ServiceUsageDto>.Failure(ChargeErrors.UsageExists());
        }

        var usage = ServiceUsage.Record(
            period,
            request.ContractId,
            request.ServiceId,
            request.Quantity
        );
        context.ServiceUsages.Add(usage);
        audit.Change([BillingPeriodAuditDefinitions.Service.Change(null, service.Code.Value)]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceUsageDto>.Success(
            new(
                usage.Id,
                usage.ContractId,
                usage.ServiceId,
                usage.Quantity,
                ReadingStatus.Official.ToCanonicalValue(),
                null
            )
        );
    }
}
