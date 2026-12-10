namespace BHMS_Backend.Web.Infrastructure.RateLimiting;

/// <summary>The named rate limit policies; endpoints refer to them only through these names.</summary>
public static class RateLimitPolicies
{
    /// <summary>Anonymous sign-in, per client IP.</summary>
    public const string Login = "login";

    /// <summary>Token renewal, per client IP; apart from login so renewals never use up sign-ins.</summary>
    public const string Refresh = "refresh";

    /// <summary>Changing or resetting a password, per signed-in user.</summary>
    public const string CredentialChange = "credential-change";

    /// <summary>Creating records whose duplicate check reveals hidden data, per signed-in user.</summary>
    public const string SensitiveCreate = "sensitive-create";

    /// <summary>Searching personal data, per signed-in user.</summary>
    public const string SensitiveSearch = "sensitive-search";

    /// <summary>Uploading a file, per signed-in user.</summary>
    public const string Upload = "upload";

    /// <summary>Running reports and their drilldowns, per signed-in user.</summary>
    public const string ReportRead = "report-read";

    /// <summary>Requests per window when configuration sets no value.</summary>
    internal static readonly IReadOnlyDictionary<string, int> DefaultPermitLimits = new Dictionary<
        string,
        int
    >(StringComparer.OrdinalIgnoreCase)
    {
        [Login] = 10,
        [Refresh] = 60,
        [CredentialChange] = 10,
        [SensitiveCreate] = 20,
        [SensitiveSearch] = 120,
        [Upload] = 20,
        [ReportRead] = 60,
    };
}
