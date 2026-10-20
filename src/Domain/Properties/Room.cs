namespace BHMS_Backend.Domain.Properties;

public sealed class Room : BaseAuditableEntity
{
    public const int TypeLabelMaxLength = 100;
    public const decimal MaximumArea = 99_999_999.99m;

    private Room() { }

    public Guid PropertyId { get; private set; }
    public Guid? BuildingId { get; private set; }
    public Guid? FloorId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string TypeLabel { get; private set; } = string.Empty;
    public decimal? Area { get; private set; }
    public Money CurrentRentalPrice { get; private set; } = null!;
    public int Capacity { get; private set; }
    public RoomStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static Room Create(
        Guid propertyId,
        Guid? buildingId,
        Guid? floorId,
        string code,
        string typeLabel,
        decimal? area,
        Money currentRentalPrice,
        int capacity,
        RoomStatus status
    )
    {
        if (
            propertyId == Guid.Empty
            || buildingId == Guid.Empty
            || floorId == Guid.Empty
            || (floorId.HasValue && !buildingId.HasValue)
        )
        {
            throw new ArgumentException(
                "A consistent Property, Building and Floor selection is required."
            );
        }
        if (
            string.IsNullOrWhiteSpace(typeLabel)
            || typeLabel.Trim().Length > TypeLabelMaxLength
            || typeLabel.Any(char.IsControl)
        )
        {
            throw new ArgumentException("A valid Room type label is required.", nameof(typeLabel));
        }
        if (!IsValidArea(area))
        {
            throw new ArgumentException(
                "Area must be positive and fit decimal(10,2).",
                nameof(area)
            );
        }
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }
        if (status is not (RoomStatus.Available or RoomStatus.Inactive))
        {
            throw new ArgumentException("A Room starts available or inactive.", nameof(status));
        }
        ArgumentNullException.ThrowIfNull(currentRentalPrice);
        var businessCode = BusinessCode.Create(code);
        return new Room
        {
            PropertyId = propertyId,
            BuildingId = buildingId,
            FloorId = floorId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            TypeLabel = typeLabel.Trim(),
            Area = area,
            CurrentRentalPrice = currentRentalPrice,
            Capacity = capacity,
            Status = status,
        };
    }

    public static bool IsValidArea(decimal? area) =>
        area is null || (area > 0 && area <= MaximumArea && decimal.Round(area.Value, 2) == area);

    public LifecycleTransitionOutcome Deactivate()
    {
        if (Status != RoomStatus.Available)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.Inactive;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public LifecycleTransitionOutcome Reactivate()
    {
        if (Status != RoomStatus.Inactive)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.Available;
        return LifecycleTransitionOutcome.Succeeded;
    }
}
