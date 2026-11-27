using System.Reflection;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>How the pipeline reads one <see cref="AuditedAttribute"/> command.</summary>
public sealed class AuditedCommand
{
    private readonly AuditOperationDefinition _definition;
    private readonly AuditOperationDefinition? _reactivation;
    private readonly PropertyInfo? _reactivate;
    private readonly PropertyInfo? _resourceId;
    private readonly PropertyInfo? _propertyId;
    private readonly PropertyInfo? _reason;

    private AuditedCommand(
        AuditOperationDefinition definition,
        AuditOperationDefinition? reactivation,
        PropertyInfo? reactivate,
        PropertyInfo? resourceId,
        PropertyInfo? propertyId,
        PropertyInfo? reason,
        string? capability,
        bool resourceIsActor
    )
    {
        _definition = definition;
        _reactivation = reactivation;
        _reactivate = reactivate;
        _resourceId = resourceId;
        _propertyId = propertyId;
        _reason = reason;
        Capability = capability;
        ResourceIsActor = resourceIsActor;
    }

    /// <summary>The capability of the command's <see cref="AuthorizeAttribute"/>, if any.</summary>
    public string? Capability { get; }

    public bool ResourceIsActor { get; }

    public AuditOperationDefinition Definition(object request) =>
        _reactivation is not null && (bool)_reactivate!.GetValue(request)!
            ? _reactivation
            : _definition;

    public Guid? ResourceId(object request) => (Guid?)_resourceId?.GetValue(request);

    public Guid? PropertyId(object request) => (Guid?)_propertyId?.GetValue(request);

    public string? Reason(object request) =>
        _reason?.GetValue(request) is string { } reason && !string.IsNullOrWhiteSpace(reason)
            ? reason.Trim()
            : null;

    internal static AuditedCommand Create(
        Type type,
        AuditedAttribute audited,
        Func<string, AuditOperationDefinition?> find
    )
    {
        var definition = find(audited.Action) ?? throw Invalid(type, "names an unknown action");
        var reactivation = audited.Reactivation is { } action
            ? find(action) ?? throw Invalid(type, "names an unknown reactivation action")
            : null;
        if (!typeof(ITransactionalRequest).IsAssignableFrom(type))
        {
            throw Invalid(type, "is not transactional");
        }
        if (reactivation is not null && reactivation.ResourceType != definition.ResourceType)
        {
            throw Invalid(type, "audits two resource types");
        }

        var reactivate = Property(type, "Reactivate", typeof(bool));
        if ((reactivation is null) != (reactivate is null))
        {
            throw Invalid(type, "must pair a reactivation action with a Reactivate flag");
        }

        var resourceId = Property(type, $"{definition.ResourceType}Id", typeof(Guid));
        if (audited.ResourceIsActor && resourceId is not null)
        {
            throw Invalid(type, "names its resource twice");
        }

        var reason = Property(type, "Reason", typeof(string));
        foreach (
            var operation in new[] { definition, reactivation }.OfType<AuditOperationDefinition>()
        )
        {
            if (operation.RequiresReason && reason is null)
            {
                throw Invalid(type, "has no Reason for an operation that requires one");
            }
            if (!operation.AllowsReason && reason is not null)
            {
                throw Invalid(type, "has a Reason its operation does not record");
            }
        }

        var authorize = type.GetCustomAttributes<AuthorizeAttribute>().ToArray();
        if (authorize.Length > 1)
        {
            throw Invalid(type, "has more than one capability");
        }
        var capability = authorize.SingleOrDefault()?.Capability;
        if (
            definition.RequiredCapability != capability
            || reactivation is not null && reactivation.RequiredCapability != capability
        )
        {
            throw Invalid(type, "is guarded by a capability its operation does not name");
        }

        return new(
            definition,
            reactivation,
            reactivate,
            resourceId,
            Property(type, "PropertyId", typeof(Guid)),
            reason,
            capability,
            audited.ResourceIsActor
        );
    }

    private static PropertyInfo? Property(Type type, string name, Type expected)
    {
        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (property is null)
        {
            return null;
        }
        var actual = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return actual == expected
            ? property
            : throw Invalid(type, $"has a {name} that is not a {expected.Name}");
    }

    private static InvalidOperationException Invalid(Type type, string problem) =>
        new($"Audited command {type.Name} {problem}.");
}
