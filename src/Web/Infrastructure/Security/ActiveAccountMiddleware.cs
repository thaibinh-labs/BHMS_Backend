using System.Security.Claims;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Web.Infrastructure.Security;

internal sealed class ActiveAccountMiddleware : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var signInManager = context.RequestServices.GetRequiredService<
                SignInManager<ApplicationUser>
            >();
            var user = await signInManager.ValidateSecurityStampAsync(context.User);

            if (user is null || !user.IsActive)
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity());
                await context.ChallengeAsync(IdentityConstants.BearerScheme);
                return;
            }
        }

        await next(context);
    }
}
