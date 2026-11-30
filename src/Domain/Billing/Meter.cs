using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// An electricity or water Meter of a Property. Its coverage is fixed at creation, because the
/// initial reading belongs to it; another coverage needs another Meter. Replacement creates a new
/// Meter and never continues the old index.
/// </summary>
public sealed class Meter : BaseAuditableEntity, IVersioned
{
    public const int SerialMaxLength = 64;
    public const int NoteMaxLength = 500;
    public const int MinimumMasterRooms = 2;

    private readonly List<MeterRoom> _rooms = [];

    private Meter() { }

    public Guid PropertyId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string? Serial { get; private set; }
    public string? NormalizedSerial { get; private set; }
    public string? Note { get; private set; }
    public UtilityType Utility { get; private set; }
    public MeterKind Kind { get; private set; }
    public MeterStatus Status { get; private set; }

    /// <summary>The Meter this one replaced, when it was created by a replacement.</summary>
    public Guid? ReplacesMeterId { get; private set; }

    public uint Version { get; private set; }
    public IReadOnlyCollection<MeterRoom> Rooms => _rooms.AsReadOnly();

    public static bool IsValidSerial(string? value) => TextRules.IsOptional(value, SerialMaxLength);

    public static bool IsValidNote(string? value) =>
        TextRules.IsOptional(value, NoteMaxLength, allowNewlines: true);

    public static bool IsValidCoverage(MeterKind kind, IReadOnlyCollection<Guid> roomIds) =>
        roomIds.All(id => id != Guid.Empty)
        && roomIds.Distinct().Count() == roomIds.Count
        && (kind == MeterKind.Room ? roomIds.Count == 1 : roomIds.Count >= MinimumMasterRooms);

    /// <summary>Creates an active Meter together with its initial reading.</summary>
    public static (Meter Meter, MeterReading Initial) Create(
        Guid propertyId,
        string code,
        string? serial,
        string? note,
        UtilityType utility,
        MeterKind kind,
        IReadOnlyCollection<Guid> roomIds,
        DateOnly readingDate,
        long value,
        DateOnly today
    )
    {
        var meter = New(propertyId, code, serial, note, utility, kind, roomIds, null);
        var initial = MeterReading.Record(
            meter.Id,
            ReadingContext.Initial,
            readingDate,
            value,
            null,
            today
        );
        return (meter, initial);
    }

    public void UpdateDetails(string code, string? serial, string? note)
    {
        var businessCode = BusinessCode.Create(code);
        Code = businessCode;
        NormalizedCode = businessCode.NormalizedValue;
        (Serial, NormalizedSerial) = NormalizeSerial(serial);
        Note = NormalizeNote(note);
    }

    public LifecycleTransitionOutcome Deactivate()
    {
        if (Status != MeterStatus.Active)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        SetStatus(MeterStatus.Inactive);
        return LifecycleTransitionOutcome.Succeeded;
    }

    public LifecycleTransitionOutcome Reactivate()
    {
        if (Status != MeterStatus.Inactive)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        SetStatus(MeterStatus.Active);
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Closes this Meter with a replacement-out reading and starts a new one with the same
    /// utility, kind and coverage and a replacement-in reading on the same day.
    /// </summary>
    public (Meter Replacement, MeterReading Out, MeterReading In) Replace(
        string code,
        string? serial,
        string? note,
        DateOnly date,
        long outValue,
        long inValue,
        MeterReading latest,
        DateOnly today
    )
    {
        if (Status != MeterStatus.Active)
        {
            throw new InvalidOperationException("Only an active Meter is replaced.");
        }
        var outReading = MeterReading.Record(
            Id,
            ReadingContext.ReplacementOut,
            date,
            outValue,
            latest,
            today
        );
        var replacement = New(
            PropertyId,
            code,
            serial,
            note,
            Utility,
            Kind,
            _rooms.Select(room => room.RoomId).ToList(),
            Id
        );
        var inReading = MeterReading.Record(
            replacement.Id,
            ReadingContext.ReplacementIn,
            date,
            inValue,
            null,
            today
        );
        SetStatus(MeterStatus.Replaced);
        return (replacement, outReading, inReading);
    }

    private static Meter New(
        Guid propertyId,
        string code,
        string? serial,
        string? note,
        UtilityType utility,
        MeterKind kind,
        IReadOnlyCollection<Guid> roomIds,
        Guid? replacesMeterId
    )
    {
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        if (!IsValidCoverage(kind, roomIds))
        {
            throw new ArgumentException(
                "A Room Meter covers one Room and a master Meter at least two distinct Rooms.",
                nameof(roomIds)
            );
        }
        var businessCode = BusinessCode.Create(code);
        var (normalizedSerial, serialKey) = NormalizeSerial(serial);
        var meter = new Meter
        {
            PropertyId = propertyId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            Serial = normalizedSerial,
            NormalizedSerial = serialKey,
            Note = NormalizeNote(note),
            Utility = utility,
            Kind = kind,
            Status = MeterStatus.Active,
            ReplacesMeterId = replacesMeterId,
        };
        meter._rooms.AddRange(roomIds.Select(roomId => new MeterRoom(meter.Id, roomId, meter)));
        return meter;
    }

    private void SetStatus(MeterStatus status)
    {
        Status = status;
        foreach (var room in _rooms)
        {
            room.Sync(this);
        }
    }

    private static (string? Serial, string? Key) NormalizeSerial(string? serial)
    {
        if (!IsValidSerial(serial))
        {
            throw new ArgumentException("A valid serial is required.", nameof(serial));
        }
        var value = TextRules.Optional(serial);
        return (value, value?.ToUpperInvariant());
    }

    private static string? NormalizeNote(string? note)
    {
        if (!IsValidNote(note))
        {
            throw new ArgumentException("A valid note is required.", nameof(note));
        }
        return TextRules.Optional(note);
    }
}

/// <summary>
/// One Room a Meter covers. Utility, kind and the active flag are copied from the Meter so the
/// database can allow only one active Meter of each kind and utility per Room.
/// </summary>
public sealed class MeterRoom
{
    private MeterRoom() { }

    internal MeterRoom(Guid meterId, Guid roomId, Meter meter)
    {
        MeterId = meterId;
        RoomId = roomId;
        Sync(meter);
    }

    public Guid MeterId { get; private set; }
    public Guid RoomId { get; private set; }
    public UtilityType Utility { get; private set; }
    public MeterKind Kind { get; private set; }
    public bool IsActive { get; private set; }

    internal void Sync(Meter meter)
    {
        Utility = meter.Utility;
        Kind = meter.Kind;
        IsActive = meter.Status == MeterStatus.Active;
    }
}
