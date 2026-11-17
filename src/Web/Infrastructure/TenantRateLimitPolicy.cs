using System.Globalization;
using System.Threading.RateLimiting;

namespace BHMS_Backend.Web.Infrastructure;

/// <summary>
/// Interim anti-enumeration limits per signed-in user (DEC-082), applied in the endpoint because a
/// document-number search is only known after the body is bound.
/// shortcut: in-memory per instance, move to a shared store before running more than one replica
/// </summary>
public sealed class TenantRateLimitPolicy : IDisposable
{
    public PartitionedRateLimiter<Guid> Create { get; } = PerUser(permitLimit: 20);

    public PartitionedRateLimiter<Guid> DocumentSearch { get; } = PerUser(permitLimit: 10);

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
        DocumentSearch.Dispose();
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
