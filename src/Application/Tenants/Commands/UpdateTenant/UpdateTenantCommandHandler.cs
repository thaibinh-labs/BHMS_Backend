using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.UpdateTenant;

public sealed class UpdateTenantCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IFileStore files,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<UpdateTenantCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        UpdateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<TenantUpdatedDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        var discardedKeys = new List<string>();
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
        var result = await mutations.ExecuteAsync(execution, cancellationToken);
        if (result.IsSuccess && discardedKeys.Count > 0)
        {
            // Committed: the rows are gone, so these files are no longer referenced.
            await files.DeleteAfterCommitAsync(discardedKeys, cancellationToken);
        }

        return result;

        async Task<Result<Tenant>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            discardedKeys.Clear();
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
                .Include(candidate => candidate.Attachments)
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

            // The primary holder of an unfinished or running Contract keeps a phone or an email,
            // wherever that Contract is.
            if (
                TextRules.Optional(request.Phone) is null
                && TextRules.Optional(request.Email) is null
                && await TenantContractGuards.IsPrimaryHolderOfOpenContractAsync(
                    context,
                    tenant.Id,
                    token
                )
            )
            {
                return Result<Tenant>.Failure(TenantErrors.PrimaryContactRequired());
            }

            // Without tenant.sensitive.read the client never saw these values, so null means keep.
            var canWriteSensitive = capabilities.Contains(Capabilities.TenantSensitiveRead);
            var before = TenantProfileAuditSnapshot.Capture(tenant);
            var previousType = tenant.IdentityDocument?.Type;
            var previousNumber = tenant.IdentityDocument?.NormalizedNumber;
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
            // Files belong to one document: removing it, or changing its type or number, ends them.
            if (
                previousType is not null
                && (
                    tenant.IdentityDocument is null
                    || tenant.IdentityDocument.Type != previousType
                    || tenant.IdentityDocument.NormalizedNumber != previousNumber
                )
            )
            {
                foreach (var discarded in tenant.RemoveAllAttachments())
                {
                    context.TenantAttachments.Remove(discarded);
                    discardedKeys.Add(discarded.BlobKey);
                }
            }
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
