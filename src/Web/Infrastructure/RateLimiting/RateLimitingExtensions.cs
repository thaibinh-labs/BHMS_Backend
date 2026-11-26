using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.Infrastructure.RateLimiting;

internal static class RateLimitingExtensions
{
    public static void AddApiRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services
            .AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .Validate(
                RateLimitingOptions.AreValid,
                $"'{RateLimitingOptions.SectionName}:Policies' may only name known policies, each with "
                    + "a PermitLimit and WindowSeconds of at least 1."
            )
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(
                RateLimitPolicies.Login,
                context => FixedWindow(context, RateLimitPolicies.Login)
            );
            options.AddPolicy(
                RateLimitPolicies.Refresh,
                context => FixedWindow(context, RateLimitPolicies.Refresh)
            );
            options.AddPolicy(
                RateLimitPolicies.CredentialChange,
                context => SlidingWindow(context, RateLimitPolicies.CredentialChange)
            );
            options.OnRejected = OnRejectedAsync;
        });
    }

    /// <summary>Requires the named policy and documents its 429.</summary>
    public static RouteHandlerBuilder WithRateLimit(
        this RouteHandlerBuilder builder,
        string policy
    ) => builder.RequireRateLimiting(policy).ProducesProblem(StatusCodes.Status429TooManyRequests);

    // Fixed windows suit the anonymous credential policies, which are counted per client IP.
    private static RateLimitPartition<string> FixedWindow(HttpContext context, string policy)
    {
        var limit = LimitOf(context, policy);
        return RateLimitPartition.GetFixedWindowLimiter(
            RateLimitPartitions.ByIp(context),
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = limit.PermitLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromSeconds(limit.WindowSeconds),
            }
        );
    }

    // Sliding windows stop the doubled burst a fixed window allows at its edge.
    private static RateLimitPartition<string> SlidingWindow(HttpContext context, string policy)
    {
        var limit = LimitOf(context, policy);
        return RateLimitPartition.GetSlidingWindowLimiter(
            RateLimitPartitions.ByUser(context),
            _ => new SlidingWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = limit.PermitLimit,
                QueueLimit = 0,
                SegmentsPerWindow = 6,
                Window = TimeSpan.FromSeconds(limit.WindowSeconds),
            }
        );
    }

    private static PolicyLimit LimitOf(HttpContext context, string policy) =>
        context
            .RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>()
            .Value.For(policy);

    private static ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken _)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }
        http.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(RateLimitingExtensions))
            .RateLimitRejected(
                http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
                    ?? "global"
            );
        // Status code pages write the shared 429 problem body.
        return ValueTask.CompletedTask;
    }
}
