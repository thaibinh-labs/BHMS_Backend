namespace BHMS_Backend.Domain.Properties;

public sealed class Building : BaseAuditableEntity, IVersioned
{
    public const int NameMaxLength = 200;

    private Building() { }

    public Guid PropertyId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public PropertyStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static Building Create(Guid propertyId, string code, string name)
    {
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }

        var businessCode = BusinessCode.Create(code);
        return new Building
        {
            PropertyId = propertyId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            Name = TextGuard.Required(name, NameMaxLength, nameof(name)),
            Status = PropertyStatus.Active,
        };
    }

    public void UpdateDetails(string name)
    {
        Name = TextGuard.Required(name, NameMaxLength, nameof(name));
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
