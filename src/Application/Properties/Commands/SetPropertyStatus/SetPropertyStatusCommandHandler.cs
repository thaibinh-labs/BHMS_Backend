using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

public sealed class SetPropertyStatusCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<SetPropertyStatusCommand, Result<PropertyStatusDto>>
{
    public async Task<Result<PropertyStatusDto>> Handle(
        SetPropertyStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        var property = await context.Properties.SingleOrDefaultAsync(
            candidate => candidate.Id == request.PropertyId,
            cancellationToken
        );
        if (property is null)
        {
            return Result<PropertyStatusDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Property,
                    request.PropertyId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        if (property.Version != request.Version)
        {
            return Result<PropertyStatusDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.PropertyConcurrencyConflict
                )
            );
        }

        var beforeStatus = property.Status.ToCanonicalValue();
        if (
            !request.Reactivate
            && await context.AnyActiveAsync(property.Id, null, null, cancellationToken)
        )
        {
            return Result<PropertyStatusDto>.Failure(PropertyErrors.ActiveDescendants());
        }

        var transition = request.Reactivate ? property.Reactivate() : property.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<PropertyStatusDto>.Failure(PropertyErrors.InvalidTransition());
        }

        context.SetOriginalVersion(property, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                property.Id,
                property.Id,
                PropertyAuditEvents.StatusChanged(beforeStatus, property.Status.ToCanonicalValue()),
                businessReason: request.Reason.Trim(),
                resourceReference: property.Code.Value
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<PropertyStatusDto>.Success(mapper.Map<PropertyStatusDto>(property));
    }
}
