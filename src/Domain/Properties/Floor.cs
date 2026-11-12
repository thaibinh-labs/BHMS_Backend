namespace BHMS_Backend.Domain.Properties;

public sealed class Floor : BaseAuditableEntity
{
    public const int NameMaxLength = 200;

    private Floor() { }

    public Guid PropertyId { get; private set; }
    public Guid BuildingId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public int? DisplayOrder { get; private set; }
    public PropertyStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static Floor Create(
        Guid propertyId,
        Guid buildingId,
        string code,
        string name,
        int? displayOrder = null
    )
    {
        if (propertyId == Guid.Empty || buildingId == Guid.Empty)
        {
            throw new ArgumentException(
                "A Property and Building are required.",
                propertyId == Guid.Empty ? nameof(propertyId) : nameof(buildingId)
            );
        }
        ValidateDisplayOrder(displayOrder);
        var businessCode = BusinessCode.Create(code);
        return new Floor
        {
            PropertyId = propertyId,
            BuildingId = buildingId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            Name = NormalizeName(name),
            DisplayOrder = displayOrder,
            Status = PropertyStatus.Active,
        };
    }

    public void UpdateDetails(string name, int? displayOrder)
    {
        var normalizedName = NormalizeName(name);
        ValidateDisplayOrder(displayOrder);
        Name = normalizedName;
        DisplayOrder = displayOrder;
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

    private static string NormalizeName(string name)
    {
        if (!TextRules.IsRequired(name, NameMaxLength))
        {
            throw new ArgumentException(
                "A name within the field limit without control characters is required.",
                nameof(name)
            );
        }
        return name.Trim();
    }

    private static void ValidateDisplayOrder(int? displayOrder)
    {
        if (displayOrder < 0)
        {
            throw new ArgumentException("Display order cannot be negative.", nameof(displayOrder));
        }
    }
}
