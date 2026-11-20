namespace BHMS_Backend.Domain.Tenants;

/// <summary>Names of the editable profile fields, as reported by an update.</summary>
public static class TenantFields
{
    public const string FullName = "FullName";
    public const string Phone = "Phone";
    public const string Email = "Email";
    public const string Gender = "Gender";
    public const string DateOfBirth = "DateOfBirth";
    public const string PermanentAddress = "PermanentAddress";
    public const string Occupation = "Occupation";
    public const string WorkplaceOrSchool = "WorkplaceOrSchool";
    public const string Note = "Note";
    public const string EmergencyContact = "EmergencyContact";
    public const string IdentityDocument = "IdentityDocument";

    public static IReadOnlyList<string> All { get; } =
    [
        FullName,
        Phone,
        Email,
        Gender,
        DateOfBirth,
        PermanentAddress,
        Occupation,
        WorkplaceOrSchool,
        Note,
        EmergencyContact,
        IdentityDocument,
    ];
}
