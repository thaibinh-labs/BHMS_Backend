using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.CreateTenant;

public sealed class CreateTenantCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<CreateTenantCommand, Result<TenantCreatedDto>>
{
    public Task<Result<TenantCreatedDto>> Handle(
        CreateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<TenantCreatedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Tenant, Result<TenantCreatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            tenant =>
                Result<TenantCreatedDto>.Success(
                    new TenantCreatedDto(tenant.Id, request.PropertyId, tenant.Version)
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
            // The unique index decides; the rejection never names the existing Tenant or Property.
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.TenantDocumentNumberUnique
                )
                    ? TenantErrors.DuplicateDocument()
                    : null,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Tenant>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            MutationAudit.Capture(
                attempt,
                request,
                new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
                null,
                request.PropertyId
            );
            // Recheck access inside the transaction, as the Property hierarchy writes do.
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                token
            );
            if (access.IsFailure)
            {
                return Result<Tenant>.Failure(access.Error);
            }
            attempt.AuditContext = attempt.AuditContext! with
            {
                Actor = access.Value.ToAuditActor(actorId),
            };
            var capabilities = access.Value.EffectiveCapabilities;
            if (
                !capabilities.Contains(Capabilities.TenantManage)
                || !request.RequiredPropertyCapabilities.All(capabilities.Contains)
            )
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

            var contact = request.EmergencyContact is { } emergency
                ? EmergencyContact.Create(
                    emergency.Name!,
                    emergency.Relationship,
                    emergency.Phone,
                    emergency.Email
                )
                : null;
            var document = request.IdentityDocument is { } identity
                ? IdentityDocument.Create(
                    identity.Type!,
                    identity.Number!,
                    identity.IssueDate,
                    identity.IssuePlace
                )
                : null;
            var tenant = Tenant.Create(
                request.PropertyId,
                new TenantProfile(
                    request.FullName!,
                    request.Phone,
                    request.Email,
                    request.Gender,
                    request.DateOfBirth,
                    request.PermanentAddress,
                    request.Occupation,
                    request.WorkplaceOrSchool,
                    request.Note
                ),
                contact,
                document,
                timeProvider.GetUtcNow()
            );
            context.Tenants.Add(tenant);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    [TenantAuditDefinitions.HasIdentityDocument.Change(null, document is not null)]
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
