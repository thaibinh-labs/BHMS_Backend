namespace BHMS_Backend.Web.Infrastructure.RateLimiting;

/// <summary>Overrides for the policy defaults in <see cref="RateLimitPolicies"/>.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public Dictionary<string, PolicyLimit> Policies { get; init; } =
        new(StringComparer.OrdinalIgnoreCase);

    public PolicyLimit For(string policy) =>
        Policies.TryGetValue(policy, out var limit)
            ? limit
            : new PolicyLimit { PermitLimit = RateLimitPolicies.DefaultPermitLimits[policy] };

    // An unknown name is a typo, which must not silently leave the default in force.
    public static bool AreValid(RateLimitingOptions options) =>
        options.Policies.All(pair =>
            RateLimitPolicies.DefaultPermitLimits.ContainsKey(pair.Key)
            && pair.Value is { PermitLimit: >= 1, WindowSeconds: >= 1 }
        );
}

public sealed class PolicyLimit
{
    public int PermitLimit { get; init; }

    public int WindowSeconds { get; init; } = 60;
}
