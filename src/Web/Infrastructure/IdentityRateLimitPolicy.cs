using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace BHMS_Backend.Web.Infrastructure;

internal static class IdentityRateLimitPolicy
{
    public const string Name = "IdentityEndpoints";

    // Refresh has its own bucket so silent token renewal by staff behind one office IP
    // does not use up the login attempts.
    public const string RefreshName = "IdentityRefresh";

    public static RateLimitPartition<string> CreatePartition(HttpContext context) =>
        CreateFixedWindow(context, permitLimit: 10);

    public static RateLimitPartition<string> CreateRefreshPartition(HttpContext context) =>
        CreateFixedWindow(context, permitLimit: 60);

    public static ValueTask WriteRetryAfterAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken
    )
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    }

    private static RateLimitPartition<string> CreateFixedWindow(
        HttpContext context,
        int permitLimit
    )
    {
        var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1),
            }
        );
    }
}
