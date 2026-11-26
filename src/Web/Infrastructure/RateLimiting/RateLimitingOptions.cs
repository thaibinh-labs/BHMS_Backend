namespace BHMS_Backend.Web.Infrastructure.RateLimiting;

/// <summary>Overrides for the policy defaults in <see cref="RateLimitPolicies"/>.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public GlobalLimits Global { get; init; } = new();

    public Dictionary<string, PolicyLimit> Policies { get; init; } =
        new(StringComparer.OrdinalIgnoreCase);

    public PolicyLimit For(string policy) =>
        Policies.TryGetValue(policy, out var limit)
            ? limit
            : new PolicyLimit { PermitLimit = RateLimitPolicies.DefaultPermitLimits[policy] };

    // An unknown name is a typo, which must not silently leave the default in force.
    public static bool AreValid(RateLimitingOptions options) =>
        options.Global.User is { TokenLimit: >= 1, TokensPerSecond: >= 1 }
        && options.Global.Anonymous is { TokenLimit: >= 1, TokensPerSecond: >= 1 }
        && options.Policies.All(pair =>
            RateLimitPolicies.DefaultPermitLimits.ContainsKey(pair.Key)
            && pair.Value is { PermitLimit: >= 1, WindowSeconds: >= 1 }
        );
}

/// <summary>The floor for every request: a burst of TokenLimit, refilled per second.</summary>
public sealed class GlobalLimits
{
    public TokenBucketLimit User { get; init; } = new() { TokenLimit = 100, TokensPerSecond = 10 };

    public TokenBucketLimit Anonymous { get; init; } =
        new() { TokenLimit = 20, TokensPerSecond = 1 };
}

public sealed class TokenBucketLimit
{
    public int TokenLimit { get; init; }

    public int TokensPerSecond { get; init; }
}

public sealed class PolicyLimit
{
    public int PermitLimit { get; init; }

    public int WindowSeconds { get; init; } = 60;
}
