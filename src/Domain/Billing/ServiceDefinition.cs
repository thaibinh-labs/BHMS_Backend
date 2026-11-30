using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// A service a Property charges for: electricity, water or another one. It is never deleted;
/// a <c>not_applicable</c> version stops it from a period.
/// </summary>
public sealed class ServiceDefinition : BaseAuditableEntity, IVersioned
{
    public const int NameMaxLength = 100;

    private ServiceDefinition() { }

    public Guid PropertyId { get; private set; }
    public BusinessCode Code { get; private set; } = null!;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public ServiceCategory Category { get; private set; }
    public uint Version { get; private set; }

    public static bool IsValidName(string? value) => TextRules.IsRequired(value, NameMaxLength);

    /// <summary>Creates the service with its default policy series (DEC-091).</summary>
    public static (ServiceDefinition Service, ServicePolicySeries DefaultSeries) Create(
        Guid propertyId,
        string code,
        string name,
        ServiceCategory category,
        string seriesName,
        ChargeTiming timing
    )
    {
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        var businessCode = BusinessCode.Create(code);
        var service = new ServiceDefinition
        {
            PropertyId = propertyId,
            Code = businessCode,
            NormalizedCode = businessCode.NormalizedValue,
            Name = ValidName(name),
            Category = category,
        };
        return (service, ServicePolicySeries.Create(service, seriesName, timing, isDefault: true));
    }

    public void Rename(string name) => Name = ValidName(name);

    private static string ValidName(string name) =>
        IsValidName(name)
            ? name.Trim()
            : throw new ArgumentException("A valid name is required.", nameof(name));
}

/// <summary>
/// One price list of a service, as a chain of versions by start month. Its timing never
/// changes; another timing needs another series.
/// </summary>
public sealed class ServicePolicySeries : BaseAuditableEntity, IVersioned
{
    private ServicePolicySeries() { }

    public Guid PropertyId { get; private set; }
    public Guid ServiceId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public ChargeTiming Timing { get; private set; }
    public bool IsDefault { get; private set; }
    public uint Version { get; private set; }

    public static ServicePolicySeries Create(
        ServiceDefinition service,
        string name,
        ChargeTiming timing,
        bool isDefault = false
    )
    {
        ArgumentNullException.ThrowIfNull(service);
        return new ServicePolicySeries
        {
            PropertyId = service.PropertyId,
            ServiceId = service.Id,
            Name = ValidName(name),
            Timing = timing,
            IsDefault = isDefault,
        };
    }

    public void Rename(string name) => Name = ValidName(name);

    public void MakeDefault() => IsDefault = true;

    public void ClearDefault() => IsDefault = false;

    private static string ValidName(string name) =>
        ServiceDefinition.IsValidName(name)
            ? name.Trim()
            : throw new ArgumentException("A valid name is required.", nameof(name));
}
