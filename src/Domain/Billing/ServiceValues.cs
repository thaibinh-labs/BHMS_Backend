using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Billing;

public enum ServiceCategory
{
    Electricity,
    Water,
    Other,
}

/// <summary>Prepaid amounts are billed ahead with the rent; arrears after the period.</summary>
public enum ChargeTiming
{
    Prepaid,
    Arrears,
}

/// <summary>The ways a service is charged.</summary>
public enum CalculationMethod
{
    /// <summary>Room Meter consumption times a fixed unit price.</summary>
    MeteredRoom,
    FixedPerRoom,
    FixedPerPerson,

    /// <summary>A recorded quantity times a unit price.</summary>
    Quantity,

    /// <summary>A zero charge with an explanation.</summary>
    Included,

    /// <summary>No charge at all.</summary>
    NotApplicable,
}

public enum PolicyVersionStatus
{
    Draft,
    Active,
    Cancelled,
}

public static class ServiceValues
{
    public static IReadOnlyList<string> Categories { get; } = ["electricity", "water", "other"];
    public static IReadOnlyList<string> Timings { get; } = ["prepaid", "arrears"];

    public static IReadOnlyList<string> Methods { get; } =
    [
        "metered_room",
        "fixed_per_room",
        "fixed_per_person",
        "quantity",
        "included",
        "not_applicable",
    ];

    public static IReadOnlyList<string> VersionStatuses { get; } =
    ["draft", StatusValues.Active, "cancelled"];

    public static string ToCanonicalValue(this ServiceCategory value) => Categories[(int)value];

    public static string ToCanonicalValue(this ChargeTiming value) => Timings[(int)value];

    /// <summary>The Meter utility a metered service reads; only electricity and water have one.</summary>
    public static UtilityType ToUtility(this ServiceCategory value) =>
        value switch
        {
            ServiceCategory.Electricity => UtilityType.Electricity,
            ServiceCategory.Water => UtilityType.Water,
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };

    public static string ToCanonicalValue(this CalculationMethod value) => Methods[(int)value];

    public static string ToCanonicalValue(this PolicyVersionStatus value) =>
        VersionStatuses[(int)value];

    public static bool TryParseCategory(string? value, out ServiceCategory category) =>
        TryParse(Categories, value, out category);

    public static bool TryParseTiming(string? value, out ChargeTiming timing) =>
        TryParse(Timings, value, out timing);

    public static bool TryParseMethod(string? value, out CalculationMethod method) =>
        TryParse(Methods, value, out method);

    public static bool TryParseVersionStatus(string? value, out PolicyVersionStatus status) =>
        TryParse(VersionStatuses, value, out status);

    public static T Parse<T>(IReadOnlyList<string> values, string value)
        where T : struct, Enum =>
        TryParse<T>(values, value, out var result)
            ? result
            : throw new ArgumentException($"Unknown {typeof(T).Name}.", nameof(value));

    private static bool TryParse<T>(IReadOnlyList<string> values, string? value, out T result)
        where T : struct, Enum
    {
        var index = -1;
        for (var i = 0; i < values.Count && value is not null; i++)
        {
            if (values[i] == value)
            {
                index = i;
                break;
            }
        }
        result = index < 0 ? default : (T)Enum.ToObject(typeof(T), index);
        return index >= 0;
    }

    /// <summary>
    /// Whether a service of this category may be charged this way: meters for electricity and
    /// water, recorded quantities for other services.
    /// </summary>
    public static bool Allows(this ServiceCategory category, CalculationMethod method) =>
        method switch
        {
            CalculationMethod.MeteredRoom => category is not ServiceCategory.Other,
            CalculationMethod.Quantity => category is ServiceCategory.Other,
            _ => true,
        };

    /// <summary>Only fixed amounts can be billed ahead.</summary>
    public static bool Allows(this ChargeTiming timing, CalculationMethod method) =>
        timing is ChargeTiming.Arrears
        || method
            is CalculationMethod.FixedPerRoom
                or CalculationMethod.FixedPerPerson
                or CalculationMethod.Included
                or CalculationMethod.NotApplicable;

    public static bool UsesUnitPrice(this CalculationMethod method) =>
        method is CalculationMethod.MeteredRoom or CalculationMethod.Quantity;

    public static bool UsesFixedAmount(this CalculationMethod method) =>
        method is CalculationMethod.FixedPerRoom or CalculationMethod.FixedPerPerson;
}
