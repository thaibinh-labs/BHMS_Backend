using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Security;

public enum AuthorizationScope { Global, Property, PropertyCollection }

public interface IPropertyRequest { Guid PropertyId { get; } }

public sealed record PropertyAccess(
    Guid PropertyId, Guid? RoleId, string? RoleName,
    IReadOnlyCollection<string> RoleCapabilities,
    IReadOnlyCollection<string> ExtraCapabilities,
    IReadOnlyCollection<string> EffectiveCapabilities,
    Guid AccessVersion, bool HasGlobalAccess)
{
    public AuditActorSnapshot ToAuditActor(Guid userId) => new(
        AuditActorKind.User, userId,
        RoleId is { } roleId ? [new AuditActorRole(roleId, RoleName ?? string.Empty)] : [],
        EffectiveCapabilities);
}

public sealed record PropertyAccessAssignment(Guid PropertyId, Guid RoleId, IReadOnlyCollection<string> ExtraCapabilities);
public sealed record UserAccessDocument(Guid UserId, Guid AccessVersion, bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments);
public sealed record RoleAccessDocument(Guid Id, string Name, Guid? PropertyId, bool IsActive,
    bool IsProtected, Guid Version, IReadOnlyCollection<string> Capabilities);
public sealed record AccessUserItem(Guid Id, string DisplayName, bool IsActive, bool IsGlobalOwner);
public sealed record AccessPage<T>(IReadOnlyCollection<T> Items, int TotalCount, int Page, int PageSize);
