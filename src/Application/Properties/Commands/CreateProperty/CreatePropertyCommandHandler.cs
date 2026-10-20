using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

public sealed class CreatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<CreatePropertyCommand, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        CreatePropertyCommand request,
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
        var actor = await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);
        var denialReason =
            !actor.Capabilities.Contains(Capabilities.PropertyCreate)
                ? AuditReasonCode.MissingCapability
            : await accessService.HasGlobalPropertyAccessAsync(actorId, cancellationToken) ? null
            : AuditReasonCode.GlobalPropertyScopeRequired;
        if (denialReason is not null)
        {
            return await PropertyMutationRejection.RejectAsync<PropertyDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.Forbidden(denialReason),
                cancellationToken,
                AuditEventFactory.Denied(
                    request.AuditOperation,
                    actor,
                    null,
                    null,
                    denialReason,
                    workflowReference: request.AuditWorkflowReference
                )
            );
        }

        var property = Property.Create(
            request.Code,
            request.Name,
            request.Address,
            request.Description
        );
        context.Properties.Add(property);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                property.Id,
                property.Id,
                PropertyAuditEvents.Created(
                    property.Code.Value,
                    property.Status.ToCanonicalValue()
                ),
                workflowReference: request.AuditWorkflowReference
            )
        );
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
            when (databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.PropertyNormalizedCodeUnique
                )
            )
        {
            return await PropertyMutationRejection.RejectAsync<PropertyDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.Duplicate("A Property with the same code already exists."),
                cancellationToken
            );
        }

        return Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property));
    }
}
