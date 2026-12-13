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
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Global);
            options.AddPolicy(
                RateLimitPolicies.Login,
                context => FixedWindow(context, RateLimitPolicies.Login, RateLimitPartitions.ByIp)
            );
            options.AddPolicy(
                RateLimitPolicies.Refresh,
                context => FixedWindow(context, RateLimitPolicies.Refresh, RateLimitPartitions.ByIp)
            );
            options.AddPolicy(
                RateLimitPolicies.CredentialChange,
                context =>
                    FixedWindow(
                        context,
                        RateLimitPolicies.CredentialChange,
                        RateLimitPartitions.ByUser
                    )
            );
            options.AddPolicy(
                RateLimitPolicies.SensitiveCreate,
                context =>
                    FixedWindow(
                        context,
                        RateLimitPolicies.SensitiveCreate,
                        RateLimitPartitions.ByUser
                    )
            );
            options.AddPolicy(
                RateLimitPolicies.SensitiveSearch,
                context =>
                    FixedWindow(
                        context,
                        RateLimitPolicies.SensitiveSearch,
                        RateLimitPartitions.ByUser
                    )
            );
            options.AddPolicy(
                RateLimitPolicies.Upload,
                context =>
                    FixedWindow(context, RateLimitPolicies.Upload, RateLimitPartitions.ByUser)
            );
            options.AddPolicy(
                RateLimitPolicies.ReportRead,
                context =>
                    FixedWindow(context, RateLimitPolicies.ReportRead, RateLimitPartitions.ByUser)
            );
            options.OnRejected = OnRejectedAsync;
        });
    }

    /// <summary>Requires the named policy and documents its 429.</summary>
    public static RouteHandlerBuilder WithRateLimit(
        this RouteHandlerBuilder builder,
        string policy
    ) => builder.RequireRateLimiting(policy).ProducesProblem(StatusCodes.Status429TooManyRequests);

    // Fixed windows give an exact Retry-After; a sliding window limiter reports none.
    private static RateLimitPartition<string> FixedWindow(
        HttpContext context,
        string policy,
        Func<HttpContext, string> partition
    )
    {
        var limit = LimitOf(context, policy);
        return RateLimitPartition.GetFixedWindowLimiter(
            partition(context),
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = limit.PermitLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromSeconds(limit.WindowSeconds),
            }
        );
    }

    // A token bucket lets a page load send its burst of reads and still caps the sustained rate.
    private static RateLimitPartition<string> Global(HttpContext context)
    {
        var global = context
            .RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>()
            .Value.Global;
        var limit = context.User.Identity?.IsAuthenticated == true ? global.User : global.Anonymous;
        return RateLimitPartition.GetTokenBucketLimiter(
            RateLimitPartitions.ByUser(context),
            _ => new TokenBucketRateLimiterOptions
            {
                AutoReplenishment = true,
                QueueLimit = 0,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                TokenLimit = limit.TokenLimit,
                TokensPerPeriod = limit.TokensPerSecond,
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
                    ?? "none"
            );
        // Status code pages write the shared 429 problem body.
        return ValueTask.CompletedTask;
    }
}
