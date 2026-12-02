using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Services.Commands.PublishPolicyVersion;

public sealed class PublishPolicyVersionCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<PublishPolicyVersionCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        PublishPolicyVersionCommand request,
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
            await context.PolicyVersions.StartTakenAsync(
                series.Id,
                version.StartMonth,
                version.Id,
                cancellationToken
            )
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.StartTaken());
        }
        if (version.Publish() != LifecycleTransitionOutcome.Succeeded)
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
