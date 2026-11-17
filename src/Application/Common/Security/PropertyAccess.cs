using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Security;

public enum AuthorizationScope
{
    Global,
    Property,
    PropertyCollection,
}

public interface IPropertyRequest
{
    Guid PropertyId { get; }
}

/// <summary>Extra capabilities at the route Property that depend on the request's content.</summary>
public interface IConditionalPropertyCapabilities : IPropertyRequest
{
    IReadOnlyCollection<string> RequiredPropertyCapabilities { get; }
}

public sealed record PropertyAccess(
    Guid PropertyId,
    Guid? RoleId,
    string? RoleName,
    IReadOnlyCollection<string> RoleCapabilities,
    IReadOnlyCollection<string> ExtraCapabilities,
    IReadOnlyCollection<string> EffectiveCapabilities,
    Guid AccessVersion,
    bool HasGlobalAccess
)
{
    public AuditActorSnapshot ToAuditActor(Guid userId) =>
        new(
            AuditActorKind.User,
            userId,
            RoleId is { } roleId ? [new AuditActorRole(roleId, RoleName ?? string.Empty)] : [],
            EffectiveCapabilities
        );
}

public sealed record PropertyAccessAssignment(
    Guid PropertyId,
    Guid RoleId,
    IReadOnlyCollection<string> ExtraCapabilities
);
