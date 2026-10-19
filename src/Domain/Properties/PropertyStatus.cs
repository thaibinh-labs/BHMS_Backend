namespace BHMS_Backend.Domain.Properties;

public enum PropertyStatus
{
    Active,
    Inactive,
}

public static class PropertyStatusExtensions
{
    public static string ToCanonicalValue(this PropertyStatus status)
    {
        return status switch
        {
            PropertyStatus.Active => "active",
            PropertyStatus.Inactive => "inactive",
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "Unknown Property status."
            ),
        };
    }

    public static PropertyStatus FromCanonicalValue(string value)
    {
        return value switch
        {
            "active" => PropertyStatus.Active,
            "inactive" => PropertyStatus.Inactive,
            _ => throw new ArgumentException("Unknown Property status.", nameof(value)),
        };
    }
}
