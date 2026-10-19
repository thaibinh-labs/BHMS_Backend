using System.Collections.Frozen;

namespace BHMS_Backend.Application.Common.Auditing;

public class AuditFieldDefinition(
    string name,
    AuditVisibilityRequirement visibility,
    IEnumerable<string>? allowedValues = null
)
{
    public string Name { get; } = name;

    public AuditVisibilityRequirement Visibility { get; } = visibility;

    public IReadOnlySet<string>? AllowedValues { get; } =
        allowedValues?.ToFrozenSet(StringComparer.Ordinal);

    // Null retains the original absence of a value, for example the before value on creation.
    public bool Accepts(string? value) =>
        value is null || AllowedValues is null || AllowedValues.Contains(value);

    public virtual bool AcceptsWrite(string? value) => Accepts(value);

    public virtual bool AcceptsAfterWrite(string? value) => AcceptsWrite(value);
}

public sealed class AuditField<T>(
    string name,
    AuditVisibilityRequirement visibility,
    Func<T, string?> encode,
    Func<string?, bool> validate,
    IEnumerable<string>? allowedValues = null,
    bool allowNullAfter = false
) : AuditFieldDefinition(name, visibility, allowedValues)
{
    public AuditFieldChange Change(T before, T after) => new(Name, encode(before), encode(after));

    public override bool AcceptsWrite(string? value) => validate(value) && Accepts(value);

    public override bool AcceptsAfterWrite(string? value) =>
        (allowNullAfter || value is not null) && AcceptsWrite(value);
}

public sealed class AuditOperationDefinition
{
    public string Action { get; }

    public string ResourceType { get; }

    public IReadOnlyDictionary<string, AuditFieldDefinition> Fields { get; }

    public bool HasSafeResourceReference { get; }

    public AuditVisibilityRequirement BusinessReason { get; }

    public string? RequiredCapability { get; }

    public bool VariableFields { get; }

    public bool RequiresReason { get; }

    public bool RequiresProperty { get; }

    public bool GlobalOnly { get; }

    public bool RequiresReference { get; }

    public bool AllowsReason { get; }

    public bool AllowsReference { get; }

    public AuditOperationDefinition(
        string action,
        string resourceType,
        IEnumerable<AuditFieldDefinition> fields,
        bool hasSafeResourceReference = false,
        AuditVisibilityRequirement? businessReason = null,
        string? requiredCapability = null,
        bool variableFields = false,
        bool requiresReason = false,
        bool requiresProperty = false,
        bool globalOnly = false,
        bool requiresReference = false,
        bool allowsReason = false,
        bool allowsReference = false
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);

        if (globalOnly && requiresProperty)
        {
            throw new ArgumentException(
                "An audit operation cannot require both global and Property context."
            );
        }

        Action = action;
        ResourceType = resourceType;

        var byName = new Dictionary<string, AuditFieldDefinition>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field.Name);

            if (!byName.TryAdd(field.Name, field))
            {
                throw new ArgumentException(
                    $"Duplicate audit field definition: {action}/{resourceType}/{field.Name}.",
                    nameof(fields)
                );
            }
        }

        Fields = byName.ToFrozenDictionary(StringComparer.Ordinal);
        HasSafeResourceReference = hasSafeResourceReference;
        BusinessReason = businessReason ?? AuditVisibilityRequirement.Denied;
        RequiredCapability = requiredCapability;
        VariableFields = variableFields;
        RequiresReason = requiresReason;
        RequiresProperty = requiresProperty;
        GlobalOnly = globalOnly;
        RequiresReference = requiresReference;
        AllowsReason = allowsReason || requiresReason;
        AllowsReference = allowsReference || requiresReference;
    }
}

public interface IAuditDefinitionProvider
{
    IEnumerable<AuditOperationDefinition> Definitions { get; }
}
