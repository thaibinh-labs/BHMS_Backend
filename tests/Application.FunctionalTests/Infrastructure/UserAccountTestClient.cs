using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

// Exercise the real Application pipeline with a scope-local actor, including concurrent callers.
internal sealed class UserAccountTestClient(IServiceProvider services)
{
    internal Task<Result<UserAccountDto>> CreateAccountAsync(
        Guid actorId,
        CreateUserAccountCommand command
    )
    {
        return SendAsync(actorId, command);
    }

    internal Task<Result<UserAccountDto>> GetAccountAsync(Guid actorId, Guid userId)
    {
        return SendAsync(actorId, new GetUserAccountQuery(userId));
    }

    internal Task<Result<UserAccountDto>> UpdateAccountAsync(
        Guid actorId,
        UpdateUserAccountCommand command
    )
    {
        return SendAsync(actorId, command);
    }

    internal Task<Result<UserAccountDto>> SetAccountStatusAsync(
        Guid actorId,
        SetUserAccountStatusCommand command
    )
    {
        return SendAsync(actorId, command);
    }

    internal Task<Result<UserAccountDto>> ResetPasswordAsync(
        Guid actorId,
        ResetUserPasswordCommand command
    )
    {
        return SendAsync(actorId, command);
    }

    internal async Task<Result> ChangePasswordAsync(Guid actorId, ChangeOwnPasswordCommand command)
    {
        var user = (TestCurrentUser)services.GetRequiredService<IUser>();
        var previous = user.OverrideId;
        user.OverrideId = actorId;
        try
        {
            return await services.GetRequiredService<ISender>().Send(command);
        }
        finally
        {
            user.OverrideId = previous;
        }
    }

    internal async Task<Result<UserAccountDto>> SetStatusAsync(
        Guid actorId,
        Guid userId,
        bool isActive
    )
    {
        var version = await services
            .GetRequiredService<IAccessService>()
            .GetAccessVersionAsync(userId);
        return await SetAccountStatusAsync(
            actorId,
            new SetUserAccountStatusCommand(
                userId,
                version,
                isActive,
                "Account status administration"
            )
        );
    }

    private async Task<T> SendAsync<T>(Guid actorId, IRequest<T> command)
    {
        var user = (TestCurrentUser)services.GetRequiredService<IUser>();
        var previous = user.OverrideId;
        user.OverrideId = actorId;
        try
        {
            return await services.GetRequiredService<ISender>().Send(command);
        }
        finally
        {
            user.OverrideId = previous;
        }
    }
}
