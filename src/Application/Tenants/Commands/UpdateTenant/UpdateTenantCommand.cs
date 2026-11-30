using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Commands.CreateTenant;

namespace BHMS_Backend.Application.Tenants.Commands.UpdateTenant;

/// <summary>Replaces every editable profile field. Null clears an optional value.</summary>
[Audited(AuditAction.UpdateTenant)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record UpdateTenantCommand(
    Guid PropertyId,
    Guid TenantId,
    string FullName,
    string? Phone,
    string? Email,
    string? Gender,
    DateOnly? DateOfBirth,
    string? PermanentAddress,
    string? Occupation,
    string? WorkplaceOrSchool,
    string? Note,
    EmergencyContactInput? EmergencyContact,
    IdentityDocumentInput? IdentityDocument,
    uint Version,
    string Reason
) : IRequest<Result<TenantUpdatedDto>>, IConditionalPropertyCapabilities, ITransactionalRequest
{
    /// <summary>Whitespace-only text becomes null, so it is not a sensitive value.</summary>
    public bool SetsSensitiveField =>
        DateOfBirth is not null
        || !string.IsNullOrWhiteSpace(PermanentAddress)
        || IdentityDocument is not null;

    // A sensitive value without tenant.sensitive.read is rejected, never dropped silently.
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        SetsSensitiveField ? [Capabilities.TenantSensitiveRead] : [];

    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [TenantConstraintNames.TenantDocumentNumberUnique] = TenantErrors.DuplicateDocument,
        };
}
