using System.Security.Claims;

namespace BHMS_Backend.Web.Infrastructure.RateLimiting;

/// <summary>Who a request counts against.</summary>
internal static class RateLimitPartitions
{
    /// <summary>The client address, after the ingress's forwarded headers are applied.</summary>
    public static string ByIp(HttpContext context) =>
        $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

    /// <summary>The signed-in user, or the client address for an anonymous request.</summary>
    public static string ByUser(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
            ? $"user:{userId}"
            : ByIp(context);
}
