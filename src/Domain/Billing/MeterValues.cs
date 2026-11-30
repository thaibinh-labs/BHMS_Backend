using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Billing;

public enum UtilityType
{
    Electricity,
    Water,
}

/// <summary>A Room Meter covers one Room; a master Meter covers several Rooms of the Property.</summary>
public enum MeterKind
{
    Room,
    Master,
}

public enum MeterStatus
{
    Active,
    Inactive,
    Replaced,
}

public enum ReadingContext
{
    Initial,
    Periodic,
    MoveIn,
    MoveOut,
    ReplacementOut,
    ReplacementIn,
}

public enum ReadingStatus
{
    Official,
    Superseded,
}

public static class UtilityTypeValues
{
    public const string Electricity = "electricity";
    public const string Water = "water";

    public static IReadOnlyList<string> All { get; } = [Electricity, Water];
}

/// <summary>The unit is fixed by the utility, so a Meter never stores one of its own.</summary>
public static class MeterUnitValues
{
    public const string KilowattHour = "kwh";
    public const string CubicMetre = "m3";
}

public static class MeterKindValues
{
    public const string Room = "room";
    public const string Master = "master";

    public static IReadOnlyList<string> All { get; } = [Room, Master];
}

public static class MeterStatusValues
{
    public const string Replaced = "replaced";

    public static IReadOnlyList<string> All { get; } =
    [StatusValues.Active, StatusValues.Inactive, Replaced];
}

public static class ReadingContextValues
{
    public const string Initial = "initial";
    public const string Periodic = "periodic";
    public const string MoveIn = "move_in";
    public const string MoveOut = "move_out";
    public const string ReplacementOut = "replacement_out";
    public const string ReplacementIn = "replacement_in";

    public static IReadOnlyList<string> All { get; } =
    [Initial, Periodic, MoveIn, MoveOut, ReplacementOut, ReplacementIn];
}

public static class ReadingStatusValues
{
    public const string Official = "official";
    public const string Superseded = "superseded";

    public static IReadOnlyList<string> All { get; } = [Official, Superseded];
}

public static class MeterValueExtensions
{
    public static string ToCanonicalValue(this UtilityType utility) =>
        utility switch
        {
            UtilityType.Electricity => UtilityTypeValues.Electricity,
            UtilityType.Water => UtilityTypeValues.Water,
            _ => throw new ArgumentOutOfRangeException(nameof(utility)),
        };

    public static string Unit(this UtilityType utility) =>
        utility switch
        {
            UtilityType.Electricity => MeterUnitValues.KilowattHour,
            UtilityType.Water => MeterUnitValues.CubicMetre,
            _ => throw new ArgumentOutOfRangeException(nameof(utility)),
        };

    public static bool TryParseUtility(string? value, out UtilityType utility)
    {
        (var known, utility) = value switch
        {
            UtilityTypeValues.Electricity => (true, UtilityType.Electricity),
            UtilityTypeValues.Water => (true, UtilityType.Water),
            _ => (false, default),
        };
        return known;
    }

    public static UtilityType ParseUtility(string value) =>
        TryParseUtility(value, out var utility)
            ? utility
            : throw new ArgumentException("Unknown utility.", nameof(value));

    public static string ToCanonicalValue(this MeterKind kind) =>
        kind switch
        {
            MeterKind.Room => MeterKindValues.Room,
            MeterKind.Master => MeterKindValues.Master,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public static bool TryParseKind(string? value, out MeterKind kind)
    {
        (var known, kind) = value switch
        {
            MeterKindValues.Room => (true, MeterKind.Room),
            MeterKindValues.Master => (true, MeterKind.Master),
            _ => (false, default),
        };
        return known;
    }

    public static MeterKind ParseKind(string value) =>
        TryParseKind(value, out var kind)
            ? kind
            : throw new ArgumentException("Unknown Meter kind.", nameof(value));

    public static string ToCanonicalValue(this MeterStatus status) =>
        status switch
        {
            MeterStatus.Active => StatusValues.Active,
            MeterStatus.Inactive => StatusValues.Inactive,
            MeterStatus.Replaced => MeterStatusValues.Replaced,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static bool TryParseStatus(string? value, out MeterStatus status)
    {
        (var known, status) = value switch
        {
            StatusValues.Active => (true, MeterStatus.Active),
            StatusValues.Inactive => (true, MeterStatus.Inactive),
            MeterStatusValues.Replaced => (true, MeterStatus.Replaced),
            _ => (false, default),
        };
        return known;
    }

    public static MeterStatus ParseStatus(string value) =>
        TryParseStatus(value, out var status)
            ? status
            : throw new ArgumentException("Unknown Meter status.", nameof(value));

    public static string ToCanonicalValue(this ReadingContext context) =>
        context switch
        {
            ReadingContext.Initial => ReadingContextValues.Initial,
            ReadingContext.Periodic => ReadingContextValues.Periodic,
            ReadingContext.MoveIn => ReadingContextValues.MoveIn,
            ReadingContext.MoveOut => ReadingContextValues.MoveOut,
            ReadingContext.ReplacementOut => ReadingContextValues.ReplacementOut,
            ReadingContext.ReplacementIn => ReadingContextValues.ReplacementIn,
            _ => throw new ArgumentOutOfRangeException(nameof(context)),
        };

    public static ReadingContext ParseContext(string value) =>
        value switch
        {
            ReadingContextValues.Initial => ReadingContext.Initial,
            ReadingContextValues.Periodic => ReadingContext.Periodic,
            ReadingContextValues.MoveIn => ReadingContext.MoveIn,
            ReadingContextValues.MoveOut => ReadingContext.MoveOut,
            ReadingContextValues.ReplacementOut => ReadingContext.ReplacementOut,
            ReadingContextValues.ReplacementIn => ReadingContext.ReplacementIn,
            _ => throw new ArgumentException("Unknown reading context.", nameof(value)),
        };

    public static string ToCanonicalValue(this ReadingStatus status) =>
        status switch
        {
            ReadingStatus.Official => ReadingStatusValues.Official,
            ReadingStatus.Superseded => ReadingStatusValues.Superseded,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static ReadingStatus ParseReadingStatus(string value) =>
        value switch
        {
            ReadingStatusValues.Official => ReadingStatus.Official,
            ReadingStatusValues.Superseded => ReadingStatus.Superseded,
            _ => throw new ArgumentException("Unknown reading status.", nameof(value)),
        };
}
