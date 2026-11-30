using System.Reflection;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>How the pipeline reads one <see cref="AuditedAttribute"/> command.</summary>
public sealed class AuditedCommand
{
    private readonly PropertyInfo? _resourceId;
    private readonly PropertyInfo? _propertyId;
    private readonly PropertyInfo? _reason;

    private AuditedCommand(
        AuditOperationDefinition definition,
        PropertyInfo? resourceId,
        PropertyInfo? propertyId,
        PropertyInfo? reason,
        string? capability,
        bool resourceIsActor
    )
    {
        Definition = definition;
        _resourceId = resourceId;
        _propertyId = propertyId;
        _reason = reason;
        Capability = capability;
        ResourceIsActor = resourceIsActor;
    }

    /// <summary>The capability of the command's <see cref="AuthorizeAttribute"/>, if any.</summary>
    public string? Capability { get; }

    public bool ResourceIsActor { get; }

    public AuditOperationDefinition Definition { get; }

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
        if (!typeof(ITransactionalRequest).IsAssignableFrom(type))
        {
            throw Invalid(type, "is not transactional");
        }

        var resourceId = Property(type, $"{definition.ResourceType}Id", typeof(Guid));
        if (audited.ResourceIsActor && resourceId is not null)
        {
            throw Invalid(type, "names its resource twice");
        }

        var reason = Property(type, "Reason", typeof(string));
        if (definition.RequiresReason && reason is null)
        {
            throw Invalid(type, "has no Reason for an operation that requires one");
        }
        if (!definition.AllowsReason && reason is not null)
        {
            throw Invalid(type, "has a Reason its operation does not record");
        }

        var authorize = type.GetCustomAttributes<AuthorizeAttribute>().ToArray();
        if (authorize.Length > 1)
        {
            throw Invalid(type, "has more than one capability");
        }
        var capability = authorize.SingleOrDefault()?.Capability;
        return new(
            definition,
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
