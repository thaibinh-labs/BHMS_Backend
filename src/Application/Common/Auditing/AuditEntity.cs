namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>
/// Which values of one domain entity type audit records and how. The pipeline compares the values
/// from when the request first tracked the entity with its values at save, and records every
/// declared field the operation lists.
/// </summary>
public abstract class AuditEntity(Type entityType, string resourceType)
{
    public Type EntityType { get; } = entityType;

    public string ResourceType { get; } = resourceType;

    /// <summary>The audit field names this map can produce.</summary>
    public abstract IEnumerable<string> FieldNames { get; }

    public static AuditEntity<T> For<T>(string resourceType, Func<T, Guid> id)
        where T : class => new(resourceType, id);

    internal abstract Guid IdOf(object entity);

    internal abstract string? ReferenceOf(object entity);

    internal abstract object?[] Capture(object entity);

    /// <summary>Changes for the operation's fields; a null <paramref name="before"/> means added.</summary>
    internal abstract IEnumerable<AuditFieldChange> Changes(
        object?[]? before,
        object?[] after,
        AuditOperationDefinition operation
    );

    /// <summary>Names of the declared values that differ; every name when added.</summary>
    internal abstract IReadOnlyList<string> ChangedNames(object?[]? before, object?[] after);
}

public sealed class AuditEntity<T> : AuditEntity
    where T : class
{
    private readonly Func<T, Guid> _id;
    private Func<T, string?> _reference = _ => null;
    private readonly List<(string Name, Func<T, object?> Read)> _values = [];
    private readonly List<(
        string Field,
        Func<object?[]?, object?[], AuditFieldChange?> Change
    )> _fields = [];

    internal AuditEntity(string resourceType, Func<T, Guid> id)
        : base(typeof(T), resourceType) => _id = id;

    public override IEnumerable<string> FieldNames => _fields.Select(entry => entry.Field);

    /// <summary>The safe reference, such as a code, for operations that carry one.</summary>
    public AuditEntity<T> Reference(Func<T, string?> read)
    {
        _reference = read;
        return this;
    }

    /// <summary>Records the value before and after, encoded by the field.</summary>
    public AuditEntity<T> Field<TValue>(AuditField<TValue> field, Func<T, TValue> read)
    {
        var index = Add(field.Name, entity => read(entity));
        _fields.Add(
            (
                field.Name,
                (before, after) =>
                    before is null ? new(field.Name, null, field.Encode((TValue)after[index]!))
                    : Equals(before[index], after[index]) ? null
                    : field.Change((TValue)before[index]!, (TValue)after[index]!)
            )
        );
        return this;
    }

    /// <summary>
    /// Records the names of the members that changed in one list field, never their values. Nothing
    /// is recorded for an added entity.
    /// </summary>
    public AuditEntity<T> Names(
        AuditField<string?> field,
        params (string Name, Func<T, object?> Read)[] members
    )
    {
        var indexes = members
            .Select(member => (member.Name, Index: Add(member.Name, member.Read)))
            .ToArray();
        _fields.Add(
            (
                field.Name,
                (before, after) =>
                {
                    if (before is null)
                    {
                        return null;
                    }
                    var changed = indexes
                        .Where(member => !Equals(before[member.Index], after[member.Index]))
                        .Select(member => member.Name)
                        .ToArray();
                    return changed.Length == 0
                        ? null
                        : field.Change(null, string.Join(',', changed));
                }
            )
        );
        return this;
    }

    internal override Guid IdOf(object entity) => _id((T)entity);

    internal override string? ReferenceOf(object entity) => _reference((T)entity);

    internal override object?[] Capture(object entity)
    {
        var typed = (T)entity;
        return _values.Select(value => value.Read(typed)).ToArray();
    }

    internal override IEnumerable<AuditFieldChange> Changes(
        object?[]? before,
        object?[] after,
        AuditOperationDefinition operation
    ) =>
        _fields
            .Where(field => operation.Fields.ContainsKey(field.Field))
            .Select(field => field.Change(before, after))
            .OfType<AuditFieldChange>();

    internal override IReadOnlyList<string> ChangedNames(object?[]? before, object?[] after) =>
        _values
            .Where((_, index) => before is null || !Equals(before[index], after[index]))
            .Select(value => value.Name)
            .ToArray();

    private int Add(string name, Func<T, object?> read)
    {
        _values.Add((name, read));
        return _values.Count - 1;
    }
}
