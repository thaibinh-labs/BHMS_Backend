using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTenantRequest(
    [property: JsonRequired] string FullName,
    string? Phone = null,
    string? Email = null,
    string? Gender = null,
    DateOnly? DateOfBirth = null,
    string? PermanentAddress = null,
    string? Occupation = null,
    string? WorkplaceOrSchool = null,
    string? Note = null,
    EmergencyContactRequest? EmergencyContact = null,
    IdentityDocumentRequest? IdentityDocument = null
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmergencyContactRequest(
    [property: JsonRequired] string Name,
    string? Relationship = null,
    string? Phone = null,
    string? Email = null
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdentityDocumentRequest(
    [property: JsonRequired] string Type,
    [property: JsonRequired] string Number,
    DateOnly? IssueDate = null,
    string? IssuePlace = null
);

/// <summary>A full replace: every member must be present, and null clears an optional value.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateTenantRequest(
    [property: JsonRequired] string FullName,
    [property: JsonRequired] string? Phone,
    [property: JsonRequired] string? Email,
    [property: JsonRequired] string? Gender,
    [property: JsonRequired] DateOnly? DateOfBirth,
    [property: JsonRequired] string? PermanentAddress,
    [property: JsonRequired] string? Occupation,
    [property: JsonRequired] string? WorkplaceOrSchool,
    [property: JsonRequired] string? Note,
    [property: JsonRequired] EmergencyContactRequest? EmergencyContact,
    [property: JsonRequired] IdentityDocumentRequest? IdentityDocument,
    [property: JsonRequired] uint Version,
    [property: JsonRequired] string Reason
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LinkTenantRequest([property: JsonRequired] uint Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EndTenantLinkRequest(
    [property: JsonRequired] uint Version,
    string? Reason = null
);

/// <summary>Search criteria travel in the body so they stay out of URLs and access logs.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchTenantsRequest(
    string? FullName = null,
    string? Phone = null,
    string? DocumentNumber = null,
    int Page = 1,
    int PageSize = 20
);

/// <summary>The Owner's whole-scope search; a Property id narrows it to Tenants not linked there.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchTenantsInScopeRequest(
    string? FullName = null,
    string? Phone = null,
    string? DocumentNumber = null,
    Guid? NotLinkedToPropertyId = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record TenantCreatedResponse(Guid Id, Guid PropertyId, uint Version);

public sealed record TenantSummaryResponse(
    Guid Id,
    string FullName,
    string? Phone,
    string Status,
    uint Version
);

public sealed record EmergencyContactResponse(
    string Name,
    string? Relationship,
    string? Phone,
    string? Email
);

public sealed record IdentityDocumentResponse(
    string Type,
    string Number,
    DateOnly? IssueDate,
    string? IssuePlace
);

/// <summary>
/// Sensitive members are omitted (the key is absent) when the caller lacks
/// tenant.sensitive.read at the route Property; null means "not provided".
/// </summary>
public sealed record TenantResponse(
    Guid Id,
    Guid PropertyId,
    string Status,
    uint Version,
    DateTimeOffset CreatedAt,
    bool Shared,
    string FullName,
    string? Phone,
    string? Email,
    string? Gender,
    string? Occupation,
    string? WorkplaceOrSchool,
    string? Note,
    EmergencyContactResponse? EmergencyContact,
    [property: JsonIgnore] bool CanReadSensitive,
    [property: SensitiveField] DateOnly? DateOfBirth,
    [property: SensitiveField] string? PermanentAddress,
    [property: SensitiveField] IdentityDocumentResponse? IdentityDocument,
    [property: SensitiveField] IReadOnlyList<TenantAttachmentResponse>? Attachments
) : ISensitiveFieldHolder;

public sealed record TenantAttachmentResponse(string Side, string ContentType, long Size);

/// <summary>Marks a response member that only tenant.sensitive.read may see.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SensitiveFieldAttribute : Attribute;

public interface ISensitiveFieldHolder
{
    bool CanReadSensitive { get; }
}

public sealed record TenantUpdatedResponse(Guid Id, Guid PropertyId, uint Version);

/// <summary>Deactivate or reactivate a Tenant. The reason is required.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantStatusRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record TenantContractRoleResponse(
    Guid ContractId,
    string ContractCode,
    string ContractStatus,
    string Role,
    bool IsPrimary,
    Guid RoomId,
    string RoomCode,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    DateOnly? ActualEndDate
);

public sealed record TenantOccupancyResponse(
    Guid Id,
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    string Status,
    DateOnly StartDate,
    DateOnly? EndDate
);
