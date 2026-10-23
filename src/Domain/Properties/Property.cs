namespace BHMS_Backend.Domain.Properties;

public sealed class Property : BaseAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int DescriptionMaxLength = 2_000;

    private Property() { }

    private Property(BusinessCode code, string name, string? address, string? description)
    {
        Code = code;
        Name = name;
        Address = address;
        Description = description;
        Status = PropertyStatus.Active;
    }

    public BusinessCode Code { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public string? Description { get; private set; }

    public PropertyStatus Status { get; private set; }

    public uint Version { get; private set; }

    public static Property Create(
        string code,
        string name,
        string? address = null,
        string? description = null
    )
    {
        return new Property(
            BusinessCode.Create(code),
            NormalizeRequired(name, NameMaxLength, nameof(name)),
            NormalizeOptional(address, AddressMaxLength, nameof(address)),
            NormalizeOptional(description, DescriptionMaxLength, nameof(description))
        );
    }

    public void UpdateDetails(string name, string? address, string? description)
    {
        var normalizedName = NormalizeRequired(name, NameMaxLength, nameof(name));
        var normalizedAddress = NormalizeOptional(address, AddressMaxLength, nameof(address));
        var normalizedDescription = NormalizeOptional(
            description,
            DescriptionMaxLength,
            nameof(description)
        );

        Name = normalizedName;
        Address = normalizedAddress;
        Description = normalizedDescription;
    }

    public LifecycleTransitionOutcome Deactivate()
    {
        if (Status != PropertyStatus.Active)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }

        Status = PropertyStatus.Inactive;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public LifecycleTransitionOutcome Reactivate()
    {
        if (Status != PropertyStatus.Inactive)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }

        Status = PropertyStatus.Active;
        return LifecycleTransitionOutcome.Succeeded;
    }

    private static string NormalizeRequired(string value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A value is required.", parameterName);
        }

        return ValidateText(value.Trim(), maxLength, parameterName);
    }

    private static string? NormalizeOptional(string? value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return ValidateText(value.Trim(), maxLength, parameterName);
    }

    private static string ValidateText(string value, int maxLength, string parameterName)
    {
        if (!TextRules.FitsAfterTrimming(value, maxLength))
        {
            throw new ArgumentException(
                $"A value cannot exceed {maxLength} characters.",
                parameterName
            );
        }

        if (!TextRules.HasNoControlCharacters(value))
        {
            throw new ArgumentException(
                "A value cannot contain control characters.",
                parameterName
            );
        }

        return value;
    }
}
