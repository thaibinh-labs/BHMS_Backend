namespace BHMS_Backend.Domain.Occupancies;

/// <summary>
/// One Tenant's stay under one Contract. The Room is the Contract's Room, never copied here.
/// Dates are business dates in Asia/Ho_Chi_Minh and the range is half open, <c>[start, end)</c>:
/// <c>end</c> is the first day the Tenant is no longer there, and no end means still there.
/// </summary>
public sealed class Occupancy : BaseEntity
{
    private Occupancy() { }

    public Guid ContractId { get; private set; }
    public Guid TenantId { get; private set; }
    public OccupancyStatus Status { get; private set; }

    /// <summary>The planned start while planned, the actual move-in once active.</summary>
    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    /// <summary>A planned stay for an initial Occupant. Its end is unknown, so it is open.</summary>
    internal static Occupancy Plan(Guid contractId, Guid tenantId, DateOnly plannedStart)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A Tenant is required.", nameof(tenantId));
        }
        return new Occupancy
        {
            ContractId = contractId,
            TenantId = tenantId,
            Status = OccupancyStatus.Planned,
            StartDate = plannedStart,
        };
    }

    /// <summary>The Tenant moved in: a planned stay becomes active from the actual date.</summary>
    internal void BeginStay(DateOnly movedInOn)
    {
        if (Status != OccupancyStatus.Planned)
        {
            throw new InvalidOperationException("Only a planned stay can begin.");
        }
        Status = OccupancyStatus.Active;
        StartDate = movedInOn;
    }

    /// <summary>Closure of the Contract: an active stay ends, and a planned one never began.</summary>
    internal void EndStay(DateOnly endsOn)
    {
        switch (Status)
        {
            case OccupancyStatus.Active:
                if (endsOn < StartDate)
                {
                    throw new ArgumentException(
                        "A stay cannot end before it starts.",
                        nameof(endsOn)
                    );
                }
                Status = OccupancyStatus.Ended;
                EndDate = endsOn;
                break;
            case OccupancyStatus.Planned:
                Status = OccupancyStatus.Cancelled;
                break;
            default:
                throw new InvalidOperationException("Only a planned or active stay can end.");
        }
    }

    /// <summary>The Contract was cancelled before anyone moved in.</summary>
    internal void CancelStay()
    {
        if (Status != OccupancyStatus.Planned)
        {
            throw new InvalidOperationException("Only a planned stay can be cancelled.");
        }
        Status = OccupancyStatus.Cancelled;
    }

    internal void Replan(DateOnly plannedStart)
    {
        if (Status != OccupancyStatus.Planned)
        {
            throw new InvalidOperationException("Only a planned stay can be replanned.");
        }
        StartDate = plannedStart;
    }

    /// <summary>
    /// Two ranges overlap when each start is before the other's end. A range whose start equals
    /// its end is empty and overlaps nothing (DEC-086). A missing end is unbounded.
    /// </summary>
    public static bool Overlaps(
        DateOnly firstStart,
        DateOnly? firstEnd,
        DateOnly secondStart,
        DateOnly? secondEnd
    )
    {
        if (firstEnd is { } a && a <= firstStart || secondEnd is { } b && b <= secondStart)
        {
            return false;
        }
        return (secondEnd is null || firstStart < secondEnd)
            && (firstEnd is null || secondStart < firstEnd);
    }

    public bool OverlapsWith(DateOnly start, DateOnly? end) =>
        Status != OccupancyStatus.Cancelled && Overlaps(StartDate, EndDate, start, end);
}
