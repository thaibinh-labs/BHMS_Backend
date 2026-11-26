using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace BHMS_Backend.Web.Infrastructure.Security;

public sealed class BrowserCorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; init; } = [];

    public static bool AreValid(BrowserCorsOptions options)
    {
        return options.AllowedOrigins.Length > 0 && options.AllowedOrigins.All(IsValidOrigin);
    }

    private static bool IsValidOrigin(string origin)
    {
        if (
            string.IsNullOrWhiteSpace(origin)
            || origin == "*"
            || origin.Contains("*", StringComparison.Ordinal)
            || origin.EndsWith("/", StringComparison.Ordinal)
            || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        )
        {
            return false;
        }

        return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment)
            && uri.AbsolutePath == "/";
    }
}

public static class BrowserCorsPolicy
{
    public const string Name = "BrowserClient";
}

internal sealed class ConfigureBrowserCorsPolicy(IOptions<BrowserCorsOptions> browserOptions)
    : IConfigureOptions<CorsOptions>
{
    public void Configure(CorsOptions options)
    {
        options.AddPolicy(
            BrowserCorsPolicy.Name,
            policy =>
                policy
                    .WithOrigins(browserOptions.Value.AllowedOrigins)
                    .WithMethods(
                        HttpMethods.Get,
                        HttpMethods.Post,
                        HttpMethods.Put,
                        HttpMethods.Delete
                    )
                    .WithHeaders(
                        HeaderNames.Authorization,
                        HeaderNames.ContentType,
                        "X-Correlation-ID",
                        IdempotencyFilter.HeaderName
                    )
                    // The SPA reads these on cross-origin responses (rate limits, replays, language).
                    .WithExposedHeaders(
                        HeaderNames.RetryAfter,
                        HeaderNames.Location,
                        HeaderNames.ContentLanguage
                    )
        );
    }
}
