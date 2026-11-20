using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Auditing;

internal sealed record EmergencyContactSnapshot(
    string Name,
    string? Relationship,
    string? Phone,
    string? Email
);

internal sealed record IdentityDocumentSnapshot(
    string Type,
    string Number,
    DateOnly? IssueDate,
    string? IssuePlace
);

/// <summary>The editable profile before or after an update, compared by value.</summary>
internal sealed record TenantProfileAuditSnapshot(
    string FullName,
    string? Phone,
    string? Email,
    string? Gender,
    DateOnly? DateOfBirth,
    string? PermanentAddress,
    string? Occupation,
    string? WorkplaceOrSchool,
    string? Note,
    EmergencyContactSnapshot? EmergencyContact,
    IdentityDocumentSnapshot? IdentityDocument
)
{
    internal const string IdentityDocumentField = nameof(IdentityDocument);

    /// <summary>The names an update may report, never values.</summary>
    internal static IReadOnlyList<string> FieldNames { get; } =
    [
        nameof(FullName),
        nameof(Phone),
        nameof(Email),
        nameof(Gender),
        nameof(DateOfBirth),
        nameof(PermanentAddress),
        nameof(Occupation),
        nameof(WorkplaceOrSchool),
        nameof(Note),
        nameof(EmergencyContact),
        IdentityDocumentField,
    ];

    internal static TenantProfileAuditSnapshot Capture(Tenant tenant) =>
        new(
            tenant.FullName,
            tenant.Phone,
            tenant.Email,
            tenant.Gender,
            tenant.DateOfBirth,
            tenant.PermanentAddress,
            tenant.Occupation,
            tenant.WorkplaceOrSchool,
            tenant.Note,
            tenant.EmergencyContact is { } contact
                ? new(contact.Name, contact.Relationship, contact.Phone, contact.Email)
                : null,
            tenant.IdentityDocument is { } document
                ? new(document.Type, document.Number, document.IssueDate, document.IssuePlace)
                : null
        );

    /// <summary>Names of the fields that differ, in <see cref="FieldNames"/> order.</summary>
    internal IReadOnlyList<string> ChangedFieldsTo(TenantProfileAuditSnapshot after)
    {
        var changed = new List<string>();
        void Track(bool differs, string field)
        {
            if (differs)
            {
                changed.Add(field);
            }
        }
        Track(FullName != after.FullName, nameof(FullName));
        Track(Phone != after.Phone, nameof(Phone));
        Track(Email != after.Email, nameof(Email));
        Track(Gender != after.Gender, nameof(Gender));
        Track(DateOfBirth != after.DateOfBirth, nameof(DateOfBirth));
        Track(PermanentAddress != after.PermanentAddress, nameof(PermanentAddress));
        Track(Occupation != after.Occupation, nameof(Occupation));
        Track(WorkplaceOrSchool != after.WorkplaceOrSchool, nameof(WorkplaceOrSchool));
        Track(Note != after.Note, nameof(Note));
        Track(EmergencyContact != after.EmergencyContact, nameof(EmergencyContact));
        Track(IdentityDocument != after.IdentityDocument, IdentityDocumentField);

        return changed;
    }
}
