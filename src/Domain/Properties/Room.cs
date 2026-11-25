namespace BHMS_Backend.Domain.Properties;

public sealed class Room : BaseAuditableEntity, IVersioned
{
    public const int TypeLabelMaxLength = 100;
    public const int MinimumCapacity = 1;
    public const int AreaPrecision = 10;
    public const int AreaScale = 2;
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
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        ValidateLocation(buildingId, floorId);
        var normalizedTypeLabel = ValidateDetails(typeLabel, area, currentRentalPrice, capacity);
        if (!IsAllowedInitialStatus(status))
        {
            throw new ArgumentException("A Room starts available or inactive.", nameof(status));
        }
        var businessCode = BusinessCode.Create(code);
        return new Room
        {
            PropertyId = propertyId,
            BuildingId = buildingId,
            FloorId = floorId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            TypeLabel = normalizedTypeLabel,
            Area = area,
            CurrentRentalPrice = currentRentalPrice,
            Capacity = capacity,
            Status = status,
        };
    }

    public void UpdateDetails(
        string typeLabel,
        decimal? area,
        Money currentRentalPrice,
        int capacity,
        Guid? buildingId,
        Guid? floorId
    )
    {
        ValidateLocation(buildingId, floorId);
        var normalizedTypeLabel = ValidateDetails(typeLabel, area, currentRentalPrice, capacity);
        TypeLabel = normalizedTypeLabel;
        Area = area;
        CurrentRentalPrice = currentRentalPrice;
        Capacity = capacity;
        BuildingId = buildingId;
        FloorId = floorId;
    }

    private static void ValidateLocation(Guid? buildingId, Guid? floorId)
    {
        if (!IsValidLocation(buildingId, floorId))
        {
            throw new ArgumentException(
                "A consistent Building and Floor selection is required.",
                nameof(floorId)
            );
        }
    }

    private static string ValidateDetails(
        string typeLabel,
        decimal? area,
        Money currentRentalPrice,
        int capacity
    )
    {
        if (!IsValidTypeLabel(typeLabel))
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
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, MinimumCapacity);
        ArgumentNullException.ThrowIfNull(currentRentalPrice);
        return typeLabel.Trim();
    }

    public static bool IsAllowedInitialStatus(RoomStatus status) =>
        status is RoomStatus.Available or RoomStatus.Inactive;

    public static bool IsValidTypeLabel(string? value) =>
        TextRules.IsRequired(value, TypeLabelMaxLength);

    public static bool HasPairedLocation(Guid? buildingId, Guid? floorId) =>
        buildingId.HasValue == floorId.HasValue;

    public static bool IsValidLocation(Guid? buildingId, Guid? floorId) =>
        buildingId != Guid.Empty && floorId != Guid.Empty && HasPairedLocation(buildingId, floorId);

    public static bool IsValidArea(decimal? area) =>
        area is null
        || (area > 0 && area <= MaximumArea && decimal.Round(area.Value, AreaScale) == area);

    /// <summary>
    /// A Contract was activated before anyone moved in. Only an available Room can be taken;
    /// the Contract orchestration calls this, never a client route.
    /// </summary>
    public LifecycleTransitionOutcome BeginMoveIn()
    {
        if (Status != RoomStatus.Available)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.PendingMoveIn;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// The Occupants moved in: from available when activation and move-in happen together, or
    /// from pending move-in when the Contract confirms it later.
    /// </summary>
    public LifecycleTransitionOutcome ConfirmOccupied()
    {
        if (Status is not (RoomStatus.Available or RoomStatus.PendingMoveIn))
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.Occupied;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// A Contract ended or was closed: the Room is no longer held and can be rented again. From
    /// pending move-in (nobody arrived) or occupied.
    /// </summary>
    public LifecycleTransitionOutcome ReleaseAfterContract()
    {
        if (Status is not (RoomStatus.PendingMoveIn or RoomStatus.Occupied))
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.Available;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Closure with the intent to stop renting: only an occupied Room goes straight to inactive.
    /// A Room nobody moved into is released first and deactivated on its own.
    /// </summary>
    public LifecycleTransitionOutcome ReleaseAndStopRenting()
    {
        if (Status != RoomStatus.Occupied)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = RoomStatus.Inactive;
        return LifecycleTransitionOutcome.Succeeded;
    }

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
