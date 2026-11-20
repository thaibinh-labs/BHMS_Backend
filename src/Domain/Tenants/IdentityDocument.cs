namespace BHMS_Backend.Domain.Tenants;

/// <summary>Owned by Tenant: at most one current document; type and number go together.</summary>
public sealed class IdentityDocument
{
    public const int NumberMaxLength = 100;
    public const int IssuePlaceMaxLength = 300;

    private IdentityDocument() { }

    public string Type { get; private set; } = string.Empty;
    public string Number { get; private set; } = string.Empty;

    /// <summary>The management-scope unique key; type is not part of it.</summary>
    public string NormalizedNumber { get; private set; } = string.Empty;
    public DateOnly? IssueDate { get; private set; }
    public string? IssuePlace { get; private set; }

    public static IdentityDocument Create(
        string type,
        string number,
        DateOnly? issueDate,
        string? issuePlace
    )
    {
        if (!IdentityDocumentType.IsValid(type))
        {
            throw new ArgumentException("A valid document type is required.", nameof(type));
        }
        if (!TenantText.IsRequired(number, NumberMaxLength))
        {
            throw new ArgumentException("A valid document number is required.", nameof(number));
        }
        if (!TenantText.IsOptional(issuePlace, IssuePlaceMaxLength))
        {
            throw new ArgumentException("The issue place is invalid.", nameof(issuePlace));
        }
        return new IdentityDocument
        {
            Type = type,
            Number = number.Trim(),
            NormalizedNumber = TenantText.NormalizeDocumentNumber(number),
            IssueDate = issueDate,
            IssuePlace = TenantText.Optional(issuePlace),
        };
    }

    public static bool IsSame(IdentityDocument? left, IdentityDocument? right) =>
        left is null || right is null
            ? left is null && right is null
            : left.Type == right.Type
                && left.Number == right.Number
                && left.IssueDate == right.IssueDate
                && left.IssuePlace == right.IssuePlace;
}

public static class IdentityDocumentType
{
    public const string Cccd = "CCCD";
    public const string Passport = "passport";
    public const string Other = "other";

    public static IReadOnlyList<string> All { get; } = [Cccd, Passport, Other];

    public static bool IsValid(string? value) => value is not null && All.Contains(value);
}
