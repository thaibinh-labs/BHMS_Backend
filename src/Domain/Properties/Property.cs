namespace BHMS_Backend.Domain.Properties;

public sealed class Property : BaseAuditableEntity, IVersioned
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
            TextGuard.Required(name, NameMaxLength, nameof(name)),
            TextGuard.Optional(address, AddressMaxLength, nameof(address)),
            TextGuard.Optional(description, DescriptionMaxLength, nameof(description))
        );
    }

    public void UpdateDetails(string name, string? address, string? description)
    {
        var normalizedName = TextGuard.Required(name, NameMaxLength, nameof(name));
        var normalizedAddress = TextGuard.Optional(address, AddressMaxLength, nameof(address));
        var normalizedDescription = TextGuard.Optional(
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
}
