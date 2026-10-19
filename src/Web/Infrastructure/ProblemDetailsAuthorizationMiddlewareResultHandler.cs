using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure;

/// <summary>
/// Preserves authentication challenge/forbid behavior while giving authorization failures the
/// same Problem Details body as exception-based failures.
/// </summary>
internal sealed class ProblemDetailsAuthorizationMiddlewareResultHandler(
    IProblemDetailsService problemDetailsService
) : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        if (authorizeResult.Challenged)
        {
            await ChallengeAsync(context, policy);
            await WriteProblemDetailsAsync(context, StatusCodes.Status401Unauthorized);
            return;
        }

        if (authorizeResult.Forbidden)
        {
            await ForbidAsync(context, policy);
            await WriteProblemDetailsAsync(context, StatusCodes.Status403Forbidden);
            return;
        }

        await next(context);
    }

    private static async Task ChallengeAsync(HttpContext context, AuthorizationPolicy policy)
    {
        if (policy.AuthenticationSchemes.Count == 0)
        {
            await context.ChallengeAsync();
            return;
        }

        foreach (var scheme in policy.AuthenticationSchemes)
        {
            await context.ChallengeAsync(scheme);
        }
    }

    private static async Task ForbidAsync(HttpContext context, AuthorizationPolicy policy)
    {
        if (policy.AuthenticationSchemes.Count == 0)
        {
            await context.ForbidAsync();
            return;
        }

        foreach (var scheme in policy.AuthenticationSchemes)
        {
            await context.ForbidAsync(scheme);
        }
    }

    private async Task WriteProblemDetailsAsync(HttpContext context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentLength = null;

        await problemDetailsService.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails { Status = statusCode },
            }
        );
    }
}
