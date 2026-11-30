namespace BHMS_Backend.Application.Access;

/// <summary>The account facts an access change checks.</summary>
public sealed record AccessUserState(Guid Id, bool IsActive, Guid AccessVersion);

public sealed record MembershipState(Guid UserId, Guid PropertyId, string Role, bool IsActive);
