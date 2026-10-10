using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<string?> GetUserNameAsync(Guid userId);

    Task CreateInactiveUserAsync(
        NewIdentityAccount account,
        string initialPassword,
        CancellationToken cancellationToken);

    Task ResetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken);

    Task ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken);

    Task InvalidateSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
