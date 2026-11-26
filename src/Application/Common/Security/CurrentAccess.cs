using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Security;

/// <summary>
/// The signed-in user's access for the current request. The authorization behaviour reads it once,
/// before validation and the handler; handlers never look access up again.
/// </summary>
public interface ICurrentAccess
{
    Guid UserId { get; }

    /// <summary>The access at the route Property of a Property-scoped request.</summary>
    PropertyAccess Property { get; }

    /// <summary>The Properties a collection request may read with its capability.</summary>
    PropertyScope Scope { get; }

    /// <summary>The actor recorded by the request's audit events.</summary>
    AuditActorSnapshot AuditActor { get; }
}

public sealed class CurrentAccess : ICurrentAccess
{
    private Guid? _userId;
    private PropertyAccess? _property;
    private PropertyScope? _scope;
    private AuditActorSnapshot? _auditActor;

    // A value the request's authorization did not read is a wiring error, never a silent default.
    public Guid UserId => _userId ?? throw Missing(nameof(UserId));

    public PropertyAccess Property => _property ?? throw Missing(nameof(Property));

    public PropertyScope Scope => _scope ?? throw Missing(nameof(Scope));

    public AuditActorSnapshot AuditActor => _auditActor ?? throw Missing(nameof(AuditActor));

    internal bool HasAuditActor => _auditActor is not null;

    internal void SetUser(Guid userId) => _userId = userId;

    internal void SetProperty(PropertyAccess property)
    {
        _property = property;
        _auditActor = property.ToAuditActor(UserId);
    }

    internal void SetScope(PropertyScope scope) => _scope = scope;

    internal void SetAuditActor(AuditActorSnapshot actor) => _auditActor = actor;

    private static InvalidOperationException Missing(string value) =>
        new($"The request's authorization did not read {value}.");
}
