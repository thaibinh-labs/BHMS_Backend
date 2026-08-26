using BHMS_Backend.Application.Common.Models;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<string?> GetUserNameAsync(string userId);

    Task<Result> SetActiveAsync(string userId, bool isActive);
}
