using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[AuthenticatedUser]
public sealed record GetCurrentUserQuery : IRequest<Result<CurrentUserDto>>;

public sealed record CurrentUserDto(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool HasGlobalPropertyAccess,
    IReadOnlyList<string> GlobalCapabilities,
    Guid AccessVersion
);

public sealed class GetCurrentUserQueryHandler(
    IUser currentUser,
    IUserAccountStore accounts,
    IAccessService access
) : IRequestHandler<GetCurrentUserQuery, Result<CurrentUserDto>>
{
    public async Task<Result<CurrentUserDto>> Handle(
        GetCurrentUserQuery request,
        CancellationToken cancellationToken
    )
    {
        if (
            currentUser.Id is not { } userId
            || await accounts.GetAsync(userId, cancellationToken) is not { IsActive: true } account
        )
        {
            return Result<CurrentUserDto>.Failure(ApplicationErrors.Unauthenticated());
        }

        var snapshot = await access.GetAccessSnapshotAsync(userId, cancellationToken);
        return Result<CurrentUserDto>.Success(
            new CurrentUserDto(
                account.Id,
                account.DisplayName,
                account.IsActive,
                await access.HasGlobalPropertyAccessAsync(userId, cancellationToken),
                snapshot.Capabilities.Order(StringComparer.Ordinal).ToArray(),
                await access.GetAccessVersionAsync(userId, cancellationToken)
            )
        );
    }
}
