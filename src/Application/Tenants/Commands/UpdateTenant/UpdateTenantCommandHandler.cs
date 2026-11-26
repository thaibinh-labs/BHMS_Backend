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
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access,
    PendingFileDeletes pendingFiles
) : IRequestHandler<UpdateTenantCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        UpdateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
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
                cancellationToken
            );
        if (tenant is null)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Tenant,
                    request.TenantId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        // A shared profile is the Owner's to change, whatever the caller's capabilities.
        if (tenant.IsShared && !access.Property.HasGlobalAccess)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.OwnerOnly());
        }
        if (tenant.Version != request.Version)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.TenantConcurrencyConflict
                )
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
                cancellationToken
            )
        )
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.PrimaryContactRequired());
        }

        // Without tenant.sensitive.read the client never saw these values, so null means keep.
        var canWriteSensitive = access.Property.EffectiveCapabilities.Contains(
            Capabilities.TenantSensitiveRead
        );
        var before = TenantProfileAuditSnapshot.Capture(tenant);
        var previousType = tenant.IdentityDocument?.Type;
        var previousNumber = tenant.IdentityDocument?.NormalizedNumber;
        var input = request.IdentityDocument;
        var document =
            !canWriteSensitive ? tenant.IdentityDocument
            : input is null ? null
            : IdentityDocument.Create(input.Type, input.Number, input.IssueDate, input.IssuePlace);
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
            // Saved here so the response carries the new version.
            await context.SaveChangesAsync(cancellationToken);
            return Result<TenantUpdatedDto>.Success(
                new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
            );
        }

        context.SetOriginalVersion(tenant, request.Version);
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
                pendingFiles.AfterCommit(discarded.BlobKey);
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
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                changes,
                businessReason: request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantUpdatedDto>.Success(
            new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
