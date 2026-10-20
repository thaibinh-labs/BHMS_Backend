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
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<CreatePropertyCommand, Result<PropertyDto>>
{
    public Task<Result<PropertyDto>> Handle(
        CreatePropertyCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<PropertyDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Property, Result<PropertyDto>>(
            MutationProfile.Properties,
            MutateAsync,
            property => Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.PropertyNormalizedCodeUnique
                )
                    ? ApplicationErrors.Duplicate(
                        "A Property with the same code already exists.",
                        AuditReasonCode.PropertyDuplicateCode
                    )
                    : null,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Property>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var actor = await accessService.GetAccessSnapshotAsync(actorId, token);
            MutationAudit.Capture(attempt, request, actor, null, null);
            var denialReason =
                !actor.Capabilities.Contains(Capabilities.PropertyCreate)
                    ? AuditReasonCode.MissingCapability
                : await accessService.HasGlobalPropertyAccessAsync(actorId, token) ? null
                : AuditReasonCode.GlobalPropertyScopeRequired;
            if (denialReason is not null)
            {
                return Result<Property>.Failure(ApplicationErrors.Forbidden(denialReason));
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
            return Result<Property>.Success(property);
        }
    }
}
