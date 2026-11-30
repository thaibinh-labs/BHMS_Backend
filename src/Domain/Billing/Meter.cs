using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// An electricity or water Meter of one Room. Its Room is fixed at creation, because the initial
/// reading belongs to it. Replacement creates a new Meter and never continues the old index.
/// </summary>
public sealed class Meter : BaseAuditableEntity, IVersioned
{
    public const int SerialMaxLength = 64;
    public const int NoteMaxLength = 500;

    private Meter() { }

    public Guid PropertyId { get; private set; }
    public Guid RoomId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string? Serial { get; private set; }
    public string? NormalizedSerial { get; private set; }
    public string? Note { get; private set; }
    public UtilityType Utility { get; private set; }
    public MeterStatus Status { get; private set; }

    /// <summary>The Meter this one replaced, when it was created by a replacement.</summary>
    public Guid? ReplacesMeterId { get; private set; }

    public uint Version { get; private set; }

    public static bool IsValidSerial(string? value) => TextRules.IsOptional(value, SerialMaxLength);

    public static bool IsValidNote(string? value) =>
        TextRules.IsOptional(value, NoteMaxLength, allowNewlines: true);

    /// <summary>Creates an active Meter together with its initial reading.</summary>
    public static (Meter Meter, MeterReading Initial) Create(
        Guid propertyId,
        Guid roomId,
        string code,
        string? serial,
        string? note,
        UtilityType utility,
        DateOnly readingDate,
        long value,
        DateOnly today
    )
    {
        var meter = New(propertyId, roomId, code, serial, note, utility, null);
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
        Status = MeterStatus.Inactive;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public LifecycleTransitionOutcome Reactivate()
    {
        if (Status != MeterStatus.Inactive)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = MeterStatus.Active;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Closes this Meter with a replacement-out reading and starts a new one on the same Room and
    /// utility, with a replacement-in reading on the same day.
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
        var replacement = New(PropertyId, RoomId, code, serial, note, Utility, Id);
        var inReading = MeterReading.Record(
            replacement.Id,
            ReadingContext.ReplacementIn,
            date,
            inValue,
            null,
            today
        );
        Status = MeterStatus.Replaced;
        return (replacement, outReading, inReading);
    }

    private static Meter New(
        Guid propertyId,
        Guid roomId,
        string code,
        string? serial,
        string? note,
        UtilityType utility,
        Guid? replacesMeterId
    )
    {
        if (propertyId == Guid.Empty || roomId == Guid.Empty)
        {
            throw new ArgumentException("A Property and a Room are required.", nameof(roomId));
        }
        var businessCode = BusinessCode.Create(code);
        var (normalizedSerial, serialKey) = NormalizeSerial(serial);
        return new Meter
        {
            PropertyId = propertyId,
            RoomId = roomId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            Serial = normalizedSerial,
            NormalizedSerial = serialKey,
            Note = NormalizeNote(note),
            Utility = utility,
            Status = MeterStatus.Active,
            ReplacesMeterId = replacesMeterId,
        };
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
