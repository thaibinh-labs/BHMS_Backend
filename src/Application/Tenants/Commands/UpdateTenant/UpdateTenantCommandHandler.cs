using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.UpdateTenant;

public sealed class UpdateTenantCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<UpdateTenantCommand, Result<TenantUpdatedDto>>
{
    public Task<Result<TenantUpdatedDto>> Handle(
        UpdateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<TenantUpdatedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Tenant, Result<TenantUpdatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            tenant =>
                Result<TenantUpdatedDto>.Success(
                    new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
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
                request.TenantId,
                request.PropertyId
            );
            // Recheck access inside the transaction, as create does.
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

            // Staff reach a Tenant only through an active link at the route Property.
            var tenant = await context
                .Tenants.Include(candidate => candidate.PropertyLinks)
                .SingleOrDefaultAsync(
                    candidate =>
                        candidate.Id == request.TenantId
                        && context.TenantPropertyLinks.Any(link =>
                            link.TenantId == candidate.Id
                            && link.PropertyId == request.PropertyId
                            && link.EndedAt == null
                        ),
                    token
                );
            if (tenant is null)
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Tenant,
                        request.TenantId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            // A shared profile is the Owner's to change, whatever the caller's capabilities.
            if (tenant.IsShared && !access.Value.HasGlobalAccess)
            {
                return Result<Tenant>.Failure(TenantErrors.OwnerOnly());
            }
            if (tenant.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Tenant>(
                    AuditReasonCode.TenantConcurrencyConflict
                );
            }

            // Without tenant.sensitive.read the client never saw these values, so null means keep.
            var canWriteSensitive = capabilities.Contains(Capabilities.TenantSensitiveRead);
            var before = TenantProfileAuditSnapshot.Capture(tenant);
            var input = request.IdentityDocument;
            var document =
                !canWriteSensitive ? tenant.IdentityDocument
                : input is null ? null
                : IdentityDocument.Create(
                    input.Type,
                    input.Number,
                    input.IssueDate,
                    input.IssuePlace
                );
            var contact = request.EmergencyContact is { } emergency
                ? EmergencyContact.Create(
                    emergency.Name,
                    emergency.Relationship,
                    emergency.Phone,
                    emergency.Email
                )
                : null;
            tenant.UpdateProfile(
                new TenantProfile(
                    request.FullName,
                    request.Phone,
                    request.Email,
                    request.Gender,
                    canWriteSensitive ? request.DateOfBirth : tenant.DateOfBirth,
                    canWriteSensitive ? request.PermanentAddress : tenant.PermanentAddress,
                    request.Occupation,
                    request.WorkplaceOrSchool,
                    request.Note
                ),
                contact,
                document,
                timeProvider.GetUtcNow()
            );
            var changed = before.ChangedFieldsTo(TenantProfileAuditSnapshot.Capture(tenant));
            if (changed.Count == 0)
            {
                // Reassigned equal nested values would still write the row and raise the version.
                context.ClearTracking();
                return Result<Tenant>.Success(tenant);
            }

            context.SetOriginalTenantVersion(tenant, request.Version);
            var changes = new List<AuditFieldChange>
            {
                TenantAuditDefinitions.ChangedFields.Change(null, string.Join(',', changed)),
            };
            if (
                changed.Contains(TenantProfileAuditSnapshot.IdentityDocumentField)
                && before.IdentityDocument is { } previous
            )
            {
                changes.Add(
                    TenantAuditDefinitions.PreviousDocumentNumber.Change(previous.Number, null)
                );
            }
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    changes,
                    businessReason: request.Reason.Trim()
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
