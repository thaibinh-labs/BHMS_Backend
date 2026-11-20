namespace BHMS_Backend.Domain.Tenants;

/// <summary>Profile values as entered; Tenant validates and normalizes them.</summary>
public sealed record TenantProfile(
    string FullName,
    string? Phone = null,
    string? Email = null,
    string? Gender = null,
    DateOnly? DateOfBirth = null,
    string? PermanentAddress = null,
    string? Occupation = null,
    string? WorkplaceOrSchool = null,
    string? Note = null
);

/// <summary>One identity per person in the management scope, independent of Room and Contract.</summary>
public sealed class Tenant : BaseAuditableEntity
{
    public const int FullNameMaxLength = 200;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 254;
    public const int PermanentAddressMaxLength = 1000;
    public const int OccupationMaxLength = 200;
    public const int WorkplaceOrSchoolMaxLength = 300;
    public const int NoteMaxLength = 2000;

    private readonly List<TenantPropertyLink> _propertyLinks = [];

    private Tenant() { }

    public string FullName { get; private set; } = string.Empty;
    public string NormalizedFullName { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? NormalizedPhone { get; private set; }
    public string? Email { get; private set; }
    public string? Gender { get; private set; }
    public DateOnly? DateOfBirth { get; private set; }
    public string? PermanentAddress { get; private set; }
    public string? Occupation { get; private set; }
    public string? WorkplaceOrSchool { get; private set; }
    public string? Note { get; private set; }
    public EmergencyContact? EmergencyContact { get; private set; }
    public IdentityDocument? IdentityDocument { get; private set; }
    public TenantStatus Status { get; private set; }
    public uint Version { get; private set; }
    public IReadOnlyCollection<TenantPropertyLink> PropertyLinks => _propertyLinks.AsReadOnly();

    /// <summary>Creates an active Tenant with an active preparation link at the Property.</summary>
    public static Tenant Create(
        Guid propertyId,
        TenantProfile profile,
        EmergencyContact? emergencyContact,
        IdentityDocument? identityDocument,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(profile);
        Validate(profile, identityDocument, BusinessCalendar.Today(now));
        var tenant = new Tenant { Status = TenantStatus.Active };
        tenant.Assign(profile, emergencyContact, identityDocument);
        tenant._propertyLinks.Add(TenantPropertyLink.Start(tenant.Id, propertyId, now));
        return tenant;
    }

    /// <summary>
    /// Replaces every editable field with the validated input and returns the names of the fields
    /// that changed, in <see cref="TenantFields.All"/> order. Nothing is written when none changed.
    /// </summary>
    public IReadOnlyList<string> UpdateProfile(
        TenantProfile profile,
        EmergencyContact? emergencyContact,
        IdentityDocument? identityDocument,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(profile);
        Validate(profile, identityDocument, BusinessCalendar.Today(now));
        var next = new Tenant();
        next.Assign(profile, emergencyContact, identityDocument);
        var differs = new Dictionary<string, bool>
        {
            [TenantFields.FullName] = FullName != next.FullName,
            [TenantFields.Phone] = Phone != next.Phone,
            [TenantFields.Email] = Email != next.Email,
            [TenantFields.Gender] = Gender != next.Gender,
            [TenantFields.DateOfBirth] = DateOfBirth != next.DateOfBirth,
            [TenantFields.PermanentAddress] = PermanentAddress != next.PermanentAddress,
            [TenantFields.Occupation] = Occupation != next.Occupation,
            [TenantFields.WorkplaceOrSchool] = WorkplaceOrSchool != next.WorkplaceOrSchool,
            [TenantFields.Note] = Note != next.Note,
            [TenantFields.EmergencyContact] = !EmergencyContact.IsSame(
                EmergencyContact,
                next.EmergencyContact
            ),
            [TenantFields.IdentityDocument] = !IdentityDocument.IsSame(
                IdentityDocument,
                next.IdentityDocument
            ),
        };
        var changed = TenantFields.All.Where(field => differs[field]).ToList();
        if (changed.Count > 0)
        {
            Assign(profile, emergencyContact, identityDocument);
        }
        return changed;
    }

    private void Assign(
        TenantProfile profile,
        EmergencyContact? emergencyContact,
        IdentityDocument? identityDocument
    )
    {
        var phone = TenantText.Optional(profile.Phone);
        FullName = profile.FullName.Trim();
        NormalizedFullName = TenantText.NormalizeName(profile.FullName);
        Phone = phone;
        NormalizedPhone = phone is null ? null : TenantText.NormalizePhone(phone);
        Email = TenantText.Optional(profile.Email);
        Gender = profile.Gender;
        DateOfBirth = profile.DateOfBirth;
        PermanentAddress = TenantText.Optional(profile.PermanentAddress);
        Occupation = TenantText.Optional(profile.Occupation);
        WorkplaceOrSchool = TenantText.Optional(profile.WorkplaceOrSchool);
        Note = TenantText.Optional(profile.Note);
        EmergencyContact = emergencyContact;
        IdentityDocument = identityDocument;
    }

    /// <summary>Today is allowed; tomorrow is not.</summary>
    public static bool IsValidDate(DateOnly? date, DateOnly today) => date is null || date <= today;

    public static bool IsValidIssueDate(DateOnly? issueDate, DateOnly? dateOfBirth) =>
        issueDate is null || dateOfBirth is null || issueDate >= dateOfBirth;

    private static void Validate(
        TenantProfile profile,
        IdentityDocument? identityDocument,
        DateOnly today
    )
    {
        if (!TenantText.IsRequired(profile.FullName, FullNameMaxLength))
        {
            throw new ArgumentException("A valid full name is required.", nameof(profile));
        }
        if (
            TenantText.Optional(profile.Phone) is { } phone
            && !TenantText.IsValidPhone(phone, PhoneMaxLength)
        )
        {
            throw new ArgumentException("The phone is invalid.", nameof(profile));
        }
        if (
            TenantText.Optional(profile.Email) is { } email
            && !TenantText.IsValidEmail(email, EmailMaxLength)
        )
        {
            throw new ArgumentException("The email is invalid.", nameof(profile));
        }
        if (profile.Gender is not null && !TenantGender.IsValid(profile.Gender))
        {
            throw new ArgumentException("The gender is invalid.", nameof(profile));
        }
        if (
            !TenantText.IsOptional(profile.PermanentAddress, PermanentAddressMaxLength, true)
            || !TenantText.IsOptional(profile.Occupation, OccupationMaxLength)
            || !TenantText.IsOptional(profile.WorkplaceOrSchool, WorkplaceOrSchoolMaxLength)
            || !TenantText.IsOptional(profile.Note, NoteMaxLength, true)
        )
        {
            throw new ArgumentException("A profile text field is invalid.", nameof(profile));
        }
        if (
            !IsValidDate(profile.DateOfBirth, today)
            || !IsValidDate(identityDocument?.IssueDate, today)
            || !IsValidIssueDate(identityDocument?.IssueDate, profile.DateOfBirth)
        )
        {
            throw new ArgumentException("A profile date is invalid.", nameof(profile));
        }
    }
}
