using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Tenants;

public enum TenantStatus
{
    Active,
    Inactive,
}

public static class TenantStatusExtensions
{
    public static string ToCanonicalValue(this TenantStatus status) =>
        status switch
        {
            TenantStatus.Active => StatusValues.Active,
            TenantStatus.Inactive => StatusValues.Inactive,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static TenantStatus FromCanonicalValue(string value) =>
        value switch
        {
            StatusValues.Active => TenantStatus.Active,
            StatusValues.Inactive => TenantStatus.Inactive,
            _ => throw new ArgumentException("Unknown Tenant status.", nameof(value)),
        };
}
