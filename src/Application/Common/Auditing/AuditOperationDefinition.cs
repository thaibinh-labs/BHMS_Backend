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

/// <summary>Fields whose value format repeats across modules.</summary>
public static class AuditField
{
    public delegate bool CanonicalParser<TValue>(string value, out TValue result);

    public static AuditField<string?> Text(
        string name,
        AuditVisibilityRequirement visibility,
        IEnumerable<string>? allowedValues = null
    ) => new(name, visibility, value => value, _ => true, allowedValues);

    /// <summary>A canonical lowercase state, such as <c>active</c>.</summary>
    public static AuditField<string?> Canonical<TValue>(
        string name,
        AuditVisibilityRequirement visibility,
        CanonicalParser<TValue> parse
    ) => new(name, visibility, value => value, value => value is null || parse(value, out _));

    /// <summary>Records only whether a value is present, never the value.</summary>
    public static AuditField<string?> Presence(
        string name,
        AuditVisibilityRequirement visibility
    ) =>
        new(
            name,
            visibility,
            AuditValueFormats.Presence,
            _ => true,
            [AuditValueFormats.Set, AuditValueFormats.Unset]
        );

    public static AuditField<int?> Integer(
        string name,
        AuditVisibilityRequirement visibility,
        bool allowNullAfter = false
    ) =>
        new(
            name,
            visibility,
            AuditValueFormats.Integer,
            AuditValueFormats.IsInteger,
            allowNullAfter: allowNullAfter
        );

    public static AuditField<Guid?> Identifier(
        string name,
        AuditVisibilityRequirement visibility,
        bool allowNullAfter = false
    ) =>
        new(
            name,
            visibility,
            AuditValueFormats.Identifier,
            AuditValueFormats.IsIdentifier,
            allowNullAfter: allowNullAfter
        );

    public static AuditField<bool?> Boolean(string name, AuditVisibilityRequirement visibility) =>
        new(name, visibility, AuditValueFormats.Boolean, AuditValueFormats.IsBoolean);

    /// <summary>A comma-separated list of field names, never their values.</summary>
    public static AuditField<string?> NameList(
        string name,
        AuditVisibilityRequirement visibility,
        IReadOnlyCollection<string> names
    ) =>
        new(
            name,
            visibility,
            value => value,
            value =>
                value is null
                || value.Split(',').All(item => names.Contains(item, StringComparer.Ordinal))
        );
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

    public string? Encode(T value) => encode(value);

    public override bool AcceptsWrite(string? value) => validate(value) && Accepts(value);

    public override bool AcceptsAfterWrite(string? value) =>
        (allowNullAfter || value is not null) && AcceptsWrite(value);
}

/// <summary>Where an operation's events sit: under one Property, or outside every Property.</summary>
public enum AuditOperationScope
{
    Property,
    Global,

    /// <summary>Either form; used only by role-era operations.</summary>
    Any,
}

/// <summary>Whether an operation records a business reason, and who may read it.</summary>
public sealed class AuditReason
{
    private AuditReason(bool allowed, bool required, AuditVisibilityRequirement visibility)
    {
        IsAllowed = allowed;
        IsRequired = required;
        Visibility = visibility;
    }

    public static AuditReason None { get; } = new(false, false, AuditVisibilityRequirement.Denied);

    public bool IsAllowed { get; }

    public bool IsRequired { get; }

    public AuditVisibilityRequirement Visibility { get; }

    public static AuditReason Optional(AuditVisibilityRequirement visibility) =>
        new(true, false, visibility);

    public static AuditReason Required(AuditVisibilityRequirement visibility) =>
        new(true, true, visibility);
}

public sealed class AuditOperationDefinition
{
    public string Action { get; }

    public string ResourceType { get; }

    public IReadOnlyDictionary<string, AuditFieldDefinition> Fields { get; }

    public AuditOperationScope Scope { get; }

    public AuditReason Reason { get; }

    /// <summary>The event carries a resource reference, such as a code, that every reader may see.</summary>
    public bool HasReference { get; }

    public bool VariableFields { get; }

    public AuditVisibilityRequirement BusinessReason => Reason.Visibility;

    public bool RequiresReason => Reason.IsRequired;

    public bool AllowsReason => Reason.IsAllowed;

    public bool RequiresProperty => Scope == AuditOperationScope.Property;

    public bool GlobalOnly => Scope == AuditOperationScope.Global;

    public AuditOperationDefinition(
        string action,
        string resourceType,
        IEnumerable<AuditFieldDefinition> fields,
        AuditOperationScope scope = AuditOperationScope.Property,
        AuditReason? reason = null,
        bool reference = false,
        bool variableFields = false
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);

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
        Scope = scope;
        Reason = reason ?? AuditReason.None;
        HasReference = reference;
        VariableFields = variableFields;
    }
}

public interface IAuditDefinitionProvider
{
    IEnumerable<AuditOperationDefinition> Definitions { get; }

    /// <summary>The entity maps whose changes the pipeline records for these operations.</summary>
    IEnumerable<AuditEntity> Entities => [];
}
