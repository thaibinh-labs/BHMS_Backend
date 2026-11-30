using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.CreateTenant;

public sealed record EmergencyContactInput(
    string Name,
    string? Relationship,
    string? Phone,
    string? Email
);

public sealed record IdentityDocumentInput(
    string Type,
    string Number,
    DateOnly? IssueDate,
    string? IssuePlace
);

[Audited(AuditAction.CreateTenant)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record CreateTenantCommand(
    Guid PropertyId,
    string FullName,
    string? Phone = null,
    string? Email = null,
    string? Gender = null,
    DateOnly? DateOfBirth = null,
    string? PermanentAddress = null,
    string? Occupation = null,
    string? WorkplaceOrSchool = null,
    string? Note = null,
    EmergencyContactInput? EmergencyContact = null,
    IdentityDocumentInput? IdentityDocument = null
) : IRequest<Result<TenantCreatedDto>>, IConditionalPropertyCapabilities, ITransactionalRequest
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
