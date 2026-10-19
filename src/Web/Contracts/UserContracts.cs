namespace BHMS_Backend.Web.Contracts;

public sealed record CurrentUserResponse(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool HasGlobalPropertyAccess,
    IReadOnlyCollection<string> GlobalCapabilities,
    Guid AccessVersion
);
