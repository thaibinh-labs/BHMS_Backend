using BHMS_Backend.Domain.Properties;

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
    private readonly List<TenantAttachment> _attachments = [];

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
    public IReadOnlyCollection<TenantAttachment> Attachments => _attachments.AsReadOnly();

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

    /// <summary>Ever linked to more than one Property, ended links included. Never cleared.</summary>
    public bool IsShared => _propertyLinks.Select(link => link.PropertyId).Distinct().Count() > 1;

    public bool HasActiveLinkAt(Guid propertyId) =>
        _propertyLinks.Any(link => link.PropertyId == propertyId && link.IsActive);

    public int ActiveLinkCount => _propertyLinks.Count(link => link.IsActive);

    /// <summary>Starts an active link. The caller adds the returned link to the context.</summary>
    public TenantPropertyLink LinkToProperty(Guid propertyId, DateTimeOffset now)
    {
        if (HasActiveLinkAt(propertyId))
        {
            throw new InvalidOperationException("The Tenant is already linked to the Property.");
        }
        var link = TenantPropertyLink.Start(Id, propertyId, now);
        _propertyLinks.Add(link);
        // A link belongs to the Tenant's consistency boundary, so the row changes and its version moves.
        LastModified = now;

        return link;
    }

    /// <summary>Ends the active link at the Property. The last active link cannot be ended.</summary>
    public void EndLink(Guid propertyId, DateTimeOffset now)
    {
        var link =
            _propertyLinks.SingleOrDefault(candidate =>
                candidate.PropertyId == propertyId && candidate.IsActive
            ) ?? throw new InvalidOperationException("The Tenant has no active link there.");
        if (ActiveLinkCount == 1)
        {
            throw new InvalidOperationException("The last active link cannot be ended.");
        }
        link.End(now);
        LastModified = now;
    }

    /// <summary>
    /// Adds the file of a side, or replaces it. The caller adds a new row to the context.
    /// <paramref name="replacedBlobKey"/> is the file the new one replaces, to delete after commit.
    /// </summary>
    public TenantAttachment SetAttachment(
        string side,
        string contentType,
        long size,
        string blobKey,
        DateTimeOffset now,
        out string? replacedBlobKey
    )
    {
        if (IdentityDocument is null)
        {
            throw new InvalidOperationException("A file needs an identity document.");
        }
        var existing = _attachments.SingleOrDefault(candidate => candidate.Side == side);
        replacedBlobKey = existing?.Replace(contentType, size, blobKey, now);
        // A file is part of the Tenant's consistency boundary, so the row changes and its version moves.
        LastModified = now;
        if (existing is not null)
        {
            return existing;
        }
        var added = TenantAttachment.Create(Id, side, contentType, size, blobKey, now);
        _attachments.Add(added);

        return added;
    }

    /// <summary>Removes the file of a side. The caller removes the row and deletes the blob.</summary>
    public TenantAttachment RemoveAttachment(string side, DateTimeOffset now)
    {
        var existing =
            _attachments.SingleOrDefault(candidate => candidate.Side == side)
            ?? throw new InvalidOperationException("The side has no file.");
        _attachments.Remove(existing);
        LastModified = now;

        return existing;
    }

    /// <summary>Removes both files, as a changed or removed document leaves them without a subject.</summary>
    public IReadOnlyList<TenantAttachment> RemoveAllAttachments()
    {
        var removed = _attachments.ToList();
        _attachments.Clear();

        return removed;
    }

    /// <summary>
    /// Active to inactive. Whether the Tenant may leave (no active Contract role, no current stay)
    /// is the caller's check, because it needs Contracts. A repeat changes nothing.
    /// </summary>
    public LifecycleTransitionOutcome Deactivate(DateTimeOffset now)
    {
        if (Status == TenantStatus.Inactive)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = TenantStatus.Inactive;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Inactive to active, so the Tenant can be chosen for new work again.</summary>
    public LifecycleTransitionOutcome Reactivate(DateTimeOffset now)
    {
        if (Status == TenantStatus.Active)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = TenantStatus.Active;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Replaces every editable field with the validated input.</summary>
    public void UpdateProfile(
        TenantProfile profile,
        EmergencyContact? emergencyContact,
        IdentityDocument? identityDocument,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(profile);
        Validate(profile, identityDocument, BusinessCalendar.Today(now));
        Assign(profile, emergencyContact, identityDocument);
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
