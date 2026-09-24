using System.Security.Claims;
using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal sealed class TestCurrentUser(IHttpContextAccessor httpContextAccessor) : IUser
{
    public Guid? Id
    {
        get
        {
            var claim = httpContextAccessor.HttpContext?.User
                .FindFirstValue(ClaimTypes.NameIdentifier);

            return Guid.TryParse(claim, out var id) ? id : TestApp.GetUserId();
        }
    }
}
