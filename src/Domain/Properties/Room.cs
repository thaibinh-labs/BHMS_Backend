namespace BHMS_Backend.Domain.Properties;

public sealed class Room : BaseAuditableEntity
{
    public const int TypeLabelMaxLength = 100;
    public const int CapacityMinimum = 1;

    private Room()
    {
    }

    private Room(
        Guid propertyId,
        Guid? buildingId,
        Guid? floorId,
        BusinessCode code,
        string typeLabel,
        decimal? area,
        Money currentRent,
        int capacity,
        RoomStatus status)
    {
        PropertyId = propertyId;
        BuildingId = buildingId;
        FloorId = floorId;
        Code = code;
        TypeLabel = typeLabel;
        Area = area;
        CurrentRent = currentRent;
        Capacity = capacity;
        Status = status;
    }

    public Guid PropertyId { get; private set; }
    public Guid? BuildingId { get; private set; }
    public Guid? FloorId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string TypeLabel { get; private set; } = string.Empty;
    public decimal? Area { get; private set; }
    public Money CurrentRent { get; private set; } = null!;
    public int Capacity { get; private set; }
    public RoomStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static Room Create(
        Guid propertyId,
        string code,
        string typeLabel,
        decimal? area,
        long currentRent,
        int capacity,
        Guid? buildingId = null,
        Guid? floorId = null,
        string currency = "VND",
        RoomStatus status = RoomStatus.Available)
    {
        if (floorId.HasValue && !buildingId.HasValue)
        {
            throw new ArgumentException("A Floor requires a Building.", nameof(floorId));
        }
        if (area is <= 0 or > 99_999_999.99m || (area.HasValue && decimal.Round(area.Value, 2) != area.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(area), "Area must be positive and fit decimal(10,2).");
        }
        if (capacity < CapacityMinimum)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least one.");
        }
        if (status is not (RoomStatus.Available or RoomStatus.Inactive))
        {
            throw new ArgumentException("A newly created Room must be available or inactive.", nameof(status));
        }

        return new Room(
            propertyId,
            buildingId,
            floorId,
            BusinessCode.Create(code),
            ValidateTypeLabel(typeLabel),
            area,
            Money.Create(currentRent, currency),
            capacity,
            status);
    }

    public bool Deactivate()
    {
        if (Status != RoomStatus.Available)
        {
            return false;
        }

        Status = RoomStatus.Inactive;
        return true;
    }

    public bool Reactivate()
    {
        if (Status != RoomStatus.Inactive)
        {
            return false;
        }

        Status = RoomStatus.Available;
        return true;
    }

    public void UpdateDetails(
        string typeLabel,
        decimal? area,
        long currentRent,
        int capacity,
        Guid? buildingId,
        Guid? floorId)
    {
        if (floorId.HasValue && !buildingId.HasValue)
        {
            throw new ArgumentException("A Floor requires a Building.", nameof(floorId));
        }
        if (area is <= 0 or > 99_999_999.99m || (area.HasValue && decimal.Round(area.Value, 2) != area.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(area), "Area must be positive and fit decimal(10,2).");
        }
        if (capacity < CapacityMinimum)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least one.");
        }

        var label = ValidateTypeLabel(typeLabel);
        var rent = Money.Create(currentRent);
        TypeLabel = label;
        Area = area;
        CurrentRent = rent;
        Capacity = capacity;
        BuildingId = buildingId;
        FloorId = floorId;
    }

    private static string ValidateTypeLabel(string value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Trim().Length > TypeLabelMaxLength
            || value.Any(char.IsControl))
        {
            throw new ArgumentException(
                $"Type label must contain 1 to {TypeLabelMaxLength} printable characters.",
                nameof(value));
        }

        return value.Trim();
    }
}
