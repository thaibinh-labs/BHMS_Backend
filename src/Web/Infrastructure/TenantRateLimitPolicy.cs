using System.Globalization;
using System.Threading.RateLimiting;

namespace BHMS_Backend.Web.Infrastructure;

/// <summary>
/// Interim anti-enumeration limit per signed-in user (DEC-082). A duplicate document number on
/// create reveals that a hidden Tenant exists, so creation is the one operation limited here.
/// shortcut: in-memory per instance, move to a shared store before running more than one replica
/// </summary>
public sealed class TenantRateLimitPolicy : IDisposable
{
    public PartitionedRateLimiter<Guid> Create { get; } = PerUser(permitLimit: 20);

    /// <summary>Returns a 429 result with Retry-After, or null when a permit was granted.</summary>
    public static IResult? Reject(
        PartitionedRateLimiter<Guid> limiter,
        Guid userId,
        HttpContext http
    )
    {
        using var lease = limiter.AttemptAcquire(userId);
        if (lease.IsAcquired)
        {
            return null;
        }
        if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }
        // Status code pages write the shared 429 problem body.
        return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    public void Dispose()
    {
        Create.Dispose();
    }

    private static PartitionedRateLimiter<Guid> PerUser(int permitLimit) =>
        PartitionedRateLimiter.Create<Guid, Guid>(userId =>
            RateLimitPartition.GetFixedWindowLimiter(
                userId,
                _ => new FixedWindowRateLimiterOptions
                {
                    AutoReplenishment = true,
                    PermitLimit = permitLimit,
                    QueueLimit = 0,
                    Window = TimeSpan.FromMinutes(1),
                }
            )
        );
}
