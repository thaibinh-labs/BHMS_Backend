namespace BHMS_Backend.Application.Tenants;

/// <summary>Holds no personal data, so the idempotency receipt holds none (DEC-079).</summary>
public sealed record TenantCreatedDto(Guid Id, Guid PropertyId, uint Version);

public sealed record TenantSummaryDto(
    Guid Id,
    string FullName,
    string? Phone,
    string Status,
    uint Version
);

public sealed record EmergencyContactDto(
    string Name,
    string? Relationship,
    string? Phone,
    string? Email
);

public sealed record IdentityDocumentDto(
    string Type,
    string Number,
    DateOnly? IssueDate,
    string? IssuePlace
);

/// <summary>Sensitive values are null unless <see cref="CanReadSensitive"/>; Web then omits them.</summary>
public sealed record TenantDto(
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
    EmergencyContactDto? EmergencyContact,
    bool CanReadSensitive,
    DateOnly? DateOfBirth,
    string? PermanentAddress,
    IdentityDocumentDto? IdentityDocument
);

/// <summary>Holds no personal data; the client loads the detail to show the profile.</summary>
public sealed record TenantUpdatedDto(Guid Id, Guid PropertyId, uint Version);
