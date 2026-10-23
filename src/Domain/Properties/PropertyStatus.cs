using BHMS_Backend.Domain.Constants;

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
            PropertyStatus.Active => StatusValues.Active,
            PropertyStatus.Inactive => StatusValues.Inactive,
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
            StatusValues.Active => PropertyStatus.Active,
            StatusValues.Inactive => PropertyStatus.Inactive,
            _ => throw new ArgumentException("Unknown Property status.", nameof(value)),
        };
    }

    public static bool TryFromCanonicalValue(string? value, out PropertyStatus status)
    {
        switch (value)
        {
            case StatusValues.Active:
                status = PropertyStatus.Active;
                return true;
            case StatusValues.Inactive:
                status = PropertyStatus.Inactive;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
