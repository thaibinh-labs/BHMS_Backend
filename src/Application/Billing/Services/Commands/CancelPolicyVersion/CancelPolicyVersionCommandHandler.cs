using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Services.Commands.CancelPolicyVersion;

public sealed class CancelPolicyVersionCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<CancelPolicyVersionCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        CancelPolicyVersionCommand request,
        CancellationToken cancellationToken
    )
    {
        var version = await context.PolicyVersions.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.VersionId && candidate.PropertyId == request.PropertyId,
            cancellationToken
        );
        var series = version is null
            ? null
            : await context.PolicySeries.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == version.SeriesId && candidate.ServiceId == request.ServiceId,
                cancellationToken
            );
        if (version is null || series is null)
        {
            return Result<ServiceChangedDto>.Failure(
                ServiceErrors.NotFound(ResourceNames.ServicePolicyVersion, request.VersionId)
            );
        }
        if (version.Version != request.Version)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Concurrency());
        }
        if (
            await context.FinalizedCharges.AnyAsync(
                charge => charge.PolicyVersionId == version.Id,
                cancellationToken
            ) || await InvoiceLocks.VersionIssuedAsync(context, version.Id, cancellationToken)
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.VersionUsed());
        }
        if (version.Cancel() != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Lifecycle());
        }
        audit.Change(ServiceAuditDefinitions.VersionChanges(series, version, false));
        context.SetOriginalVersion(version, request.Version);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(
            new(version.Id, series.ServiceId, version.Version)
        );
    }
}
