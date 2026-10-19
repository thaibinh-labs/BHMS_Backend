using System.Security.Claims;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Web.Services;

public class CurrentUser : IUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? Id
    {
        get
        {
            var claim = _httpContextAccessor.HttpContext?.User?.FindFirstValue(
                ClaimTypes.NameIdentifier
            );

            return Guid.TryParse(claim, out var id) ? id : null;
        }
    }
}
