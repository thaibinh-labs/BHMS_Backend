using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<string?> GetUserNameAsync(Guid userId);

    Task<Result> CreateInactiveUserAsync(
        NewIdentityAccount account,
        string initialPassword,
        CancellationToken cancellationToken
    );

    Task<Result> ResetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken
    );

    Task<Result> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken
    );

    Task<Result> InvalidateSessionsAsync(Guid userId, CancellationToken cancellationToken);
}
