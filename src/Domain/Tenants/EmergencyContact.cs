namespace BHMS_Backend.Domain.Tenants;

/// <summary>Owned by Tenant: a name plus at least one way to reach the contact.</summary>
public sealed class EmergencyContact
{
    public const int NameMaxLength = 200;
    public const int RelationshipMaxLength = 100;

    private EmergencyContact() { }

    public string Name { get; private set; } = string.Empty;
    public string? Relationship { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }

    public static EmergencyContact Create(
        string name,
        string? relationship,
        string? phone,
        string? email
    )
    {
        if (!TenantText.IsRequired(name, NameMaxLength))
        {
            throw new ArgumentException("A valid contact name is required.", nameof(name));
        }
        if (!TenantText.IsOptional(relationship, RelationshipMaxLength))
        {
            throw new ArgumentException("The relationship is invalid.", nameof(relationship));
        }
        phone = TenantText.Optional(phone);
        email = TenantText.Optional(email);
        if (phone is null && email is null)
        {
            throw new ArgumentException("A phone or an email is required.", nameof(phone));
        }
        if (phone is not null && !TenantText.IsValidPhone(phone, Tenant.PhoneMaxLength))
        {
            throw new ArgumentException("The phone is invalid.", nameof(phone));
        }
        if (email is not null && !TenantText.IsValidEmail(email, Tenant.EmailMaxLength))
        {
            throw new ArgumentException("The email is invalid.", nameof(email));
        }
        return new EmergencyContact
        {
            Name = name.Trim(),
            Relationship = TenantText.Optional(relationship),
            Phone = phone,
            Email = email,
        };
    }

    public static bool IsSame(EmergencyContact? left, EmergencyContact? right) =>
        left is null || right is null
            ? left is null && right is null
            : left.Name == right.Name
                && left.Relationship == right.Relationship
                && left.Phone == right.Phone
                && left.Email == right.Email;
}
