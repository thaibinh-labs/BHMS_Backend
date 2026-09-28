namespace BHMS_Backend.Domain.Properties;

public sealed class Floor : BaseAuditableEntity
{
    private Floor()
    {
    }

    private Floor(
        Guid propertyId,
        Guid buildingId,
        BusinessCode code,
        string name)
    {
        PropertyId = propertyId;
        BuildingId = buildingId;
        Code = code;
        Name = name;
        Status = PropertyStatus.Active;
    }

    public Guid PropertyId { get; private set; }
    public Guid BuildingId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public PropertyStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static Floor Create(
        Guid propertyId,
        Guid buildingId,
        string code,
        string name)
    {
        var businessCode = BusinessCode.Create(code);
        var validatedName = ValidateName(name);

        return new Floor(propertyId, buildingId, businessCode, validatedName);
    }

    public void UpdateDetails(string name)
    {
        Name = ValidateName(name);
    }

    public bool Deactivate()
    {
        if (Status != PropertyStatus.Active)
        {
            return false;
        }

        Status = PropertyStatus.Inactive;
        return true;
    }

    public bool Reactivate()
    {
        if (Status != PropertyStatus.Inactive)
        {
            return false;
        }

        Status = PropertyStatus.Active;
        return true;
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name.Trim().Length > 200
            || name.Any(char.IsControl))
        {
            throw new ArgumentException(
                "Name must contain 1 to 200 printable characters.",
                nameof(name));
        }

        return name.Trim();
    }
}
