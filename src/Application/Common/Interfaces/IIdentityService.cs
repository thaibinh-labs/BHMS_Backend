using BHMS_Backend.Application.Common.Models;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<string?> GetUserNameAsync(string userId);

    Task<Result> SetActiveAsync(
        string actorUserId,
        string userId,
        bool isActive,
        CancellationToken cancellationToken = default);
}
