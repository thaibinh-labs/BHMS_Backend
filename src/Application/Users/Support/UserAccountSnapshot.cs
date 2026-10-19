namespace BHMS_Backend.Application.Users;

public sealed record UserAccountSnapshot(
    Guid Id,
    string LoginIdentifier,
    string DisplayName,
    bool IsActive,
    Guid AccessVersion,
    DateTimeOffset? CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTimeOffset? LastModifiedAtUtc,
    Guid? LastModifiedByUserId
);

public sealed record NewIdentityAccount(
    Guid Id,
    string LoginIdentifier,
    string DisplayName,
    Guid ActorId,
    DateTimeOffset CreatedAtUtc
);
