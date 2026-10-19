using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace BHMS_Backend.Web.Infrastructure;

internal static class IdentityRateLimitPolicy
{
    public const string Name = "IdentityEndpoints";

    public static RateLimitPartition<string> CreatePartition(HttpContext context)
    {
        var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1),
            }
        );
    }
}
