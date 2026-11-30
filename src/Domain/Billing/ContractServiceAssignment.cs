namespace BHMS_Backend.Domain.Billing;

/// <summary>What a Contract uses for a service from a month on.</summary>
public enum AssignmentChoice
{
    /// <summary>Another series of the same service.</summary>
    Series,

    /// <summary>The Contract does not use the service.</summary>
    NotApplicable,

    /// <summary>Back to the service's default series.</summary>
    Default,
}

/// <summary>
/// One change of the series a Contract uses for a service, from a month on. Records are never
/// edited or deleted, so the history stays; for a month the latest record that has started wins,
/// and a Contract without one uses the default series (DEC-088, DEC-091).
/// </summary>
public sealed class ContractServiceAssignment : BaseAuditableEntity
{
    public const int ReasonMaxLength = 500;

    public static IReadOnlyList<string> Choices { get; } = ["series", "not_applicable", "default"];

    private ContractServiceAssignment() { }

    public Guid PropertyId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid ServiceId { get; private set; }
    public DateOnly StartMonth { get; private set; }
    public AssignmentChoice Choice { get; private set; }

    /// <summary>The chosen series; only for <see cref="AssignmentChoice.Series"/>.</summary>
    public Guid? SeriesId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public static ContractServiceAssignment Create(
        Guid propertyId,
        Guid contractId,
        ServicePolicySeries? series,
        Guid serviceId,
        DateOnly startMonth,
        AssignmentChoice choice,
        string reason
    )
    {
        if (propertyId == Guid.Empty || contractId == Guid.Empty || serviceId == Guid.Empty)
        {
            throw new ArgumentException("A Property, a Contract and a service are required.");
        }
        if ((choice == AssignmentChoice.Series) != (series is not null))
        {
            throw new ArgumentException("Only a series choice names a series.", nameof(series));
        }
        if (
            series is not null
            && (series.ServiceId != serviceId || series.PropertyId != propertyId)
        )
        {
            throw new ArgumentException("The series belongs to another service.", nameof(series));
        }
        if (startMonth.Day != 1)
        {
            throw new ArgumentException("An assignment starts on a month.", nameof(startMonth));
        }
        if (!TextRules.IsRequired(reason, ReasonMaxLength))
        {
            throw new ArgumentException("A reason is required.", nameof(reason));
        }
        return new ContractServiceAssignment
        {
            PropertyId = propertyId,
            ContractId = contractId,
            ServiceId = serviceId,
            StartMonth = startMonth,
            Choice = choice,
            SeriesId = series?.Id,
            Reason = reason.Trim(),
        };
    }

    public static string ToCanonicalValue(AssignmentChoice choice) => Choices[(int)choice];

    public static AssignmentChoice ParseChoice(string value) =>
        TryParseChoice(value, out var choice)
            ? choice
            : throw new ArgumentException("Unknown assignment choice.", nameof(value));

    public static bool TryParseChoice(string? value, out AssignmentChoice choice)
    {
        for (var index = 0; index < Choices.Count; index++)
        {
            if (Choices[index] == value)
            {
                choice = (AssignmentChoice)index;
                return true;
            }
        }
        choice = default;
        return false;
    }
}
