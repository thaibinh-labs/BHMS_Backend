using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<UpdatePropertyCommand, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        UpdatePropertyCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<PropertyDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        await using var transaction = await context.BeginSerializableTransactionAsync(
            cancellationToken
        );
        var access = await accessService.GetPropertyAccessAsync(
            actorId,
            request.PropertyId,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return await PropertyMutationRejection.RejectAsync<PropertyDto>(
                context,
                transaction,
                auditService,
                access.Error,
                cancellationToken
            );
        }
        var actor = access.Value.ToAuditActor(actorId);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
        {
            return await PropertyMutationRejection.RejectAsync<PropertyDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability),
                cancellationToken,
                AuditEventFactory.Denied(
                    request.AuditOperation,
                    actor,
                    request.PropertyId,
                    null,
                    AuditReasonCode.MissingCapability
                )
            );
        }

        var scope = await scopeResolver.ResolveAsync(actorId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var property = await context.Properties.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.PropertyId
                && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)),
            cancellationToken
        );
        if (property is null)
        {
            return await PropertyMutationRejection.RejectAsync<PropertyDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.NotFound(
                    "Property",
                    request.PropertyId,
                    AuditReasonCode.TargetNotFound
                ),
                cancellationToken,
                AuditEventFactory.Denied(
                    request.AuditOperation,
                    actor,
                    request.PropertyId,
                    null,
                    AuditReasonCode.TargetNotFound
                )
            );
        }

        // An unchanged payload must not bypass the optimistic revision contract.
        if (property.Version != request.Version)
        {
            return await ConcurrencyAsync();
        }

        var before = new PropertyDetailsAuditSnapshot(
            property.Name,
            property.Address,
            property.Description
        );
        property.UpdateDetails(request.Name, request.Address, request.Description);
        var after = new PropertyDetailsAuditSnapshot(
            property.Name,
            property.Address,
            property.Description
        );
        context.SetOriginalPropertyVersion(property, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                property.Id,
                property.Id,
                PropertyAuditEvents.Updated(before, after)
            )
        );
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
            when (exception is DbUpdateConcurrencyException
                || databaseExceptionClassifier.IsSerializationFailure(exception)
            )
        {
            return await ConcurrencyAsync();
        }

        return Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property));

        async Task<Result<PropertyDto>> ConcurrencyAsync()
        {
            await PropertyMutationRejection.RollbackAsync(context, transaction, cancellationToken);
            var currentVersion = await context
                .Properties.AsNoTracking()
                .Where(candidate =>
                    candidate.Id == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id))
                )
                .Select(candidate => (uint?)candidate.Version)
                .SingleOrDefaultAsync(cancellationToken);
            return Result<PropertyDto>.Failure(
                currentVersion is null
                    ? ApplicationErrors.NotFound("Property", request.PropertyId)
                    : PropertyErrors.Concurrency(
                        "The Property changed after it was read. Reload and retry.",
                        currentVersion
                    )
            );
        }
    }
}
