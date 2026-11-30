namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>What a handler adds to its request's audit event; the pipeline records the rest.</summary>
public interface IAuditScope
{
    /// <summary>Names the resource when the command has no id for it, such as a create.</summary>
    void Resource(Guid id, string? reference = null);

    void Change(AuditFieldChange change);

    void Change(IEnumerable<AuditFieldChange> changes);

    void Workflow(string reference);

    /// <summary>The request changed nothing, so no success event is recorded.</summary>
    void Skip();

    /// <summary>
    /// The names of the recorded values of a mapped entity that differ from when the request
    /// first tracked it; every name for an added entity.
    /// </summary>
    IReadOnlyList<string> Changed(object entity);
}

/// <summary>
/// Per request: the handler's additions, and a snapshot of every mapped entity taken when
/// persistence first tracks it, so the recorder can find what changed.
/// </summary>
public sealed class AuditScope(AuditCatalog catalog) : IAuditScope
{
    private readonly List<AuditFieldChange> _changes = [];
    private readonly Dictionary<(Type, Guid), Tracked> _tracked = [];

    internal Guid? ResourceId { get; private set; }

    internal string? Reference { get; private set; }

    internal string? WorkflowReference { get; private set; }

    internal bool Skipped { get; private set; }

    internal IReadOnlyCollection<AuditFieldChange> Changes => _changes;

    public void Resource(Guid id, string? reference = null)
    {
        ResourceId = id;
        Reference = reference;
    }

    public void Change(AuditFieldChange change) => _changes.Add(change);

    public void Change(IEnumerable<AuditFieldChange> changes) => _changes.AddRange(changes);

    public void Workflow(string reference) => WorkflowReference = reference;

    public void Skip() => Skipped = true;

    public IReadOnlyList<string> Changed(object entity)
    {
        var tracked =
            Find(entity)
            ?? throw new InvalidOperationException(
                $"{entity.GetType().Name} is not a tracked audit entity."
            );
        return tracked.Map.ChangedNames(tracked.Before, tracked.Map.Capture(entity));
    }

    /// <summary>
    /// Called by persistence when it starts tracking an entity. The same instance keeps its first
    /// snapshot; another instance with the same id means the earlier one was detached.
    /// </summary>
    public void Track(object entity, bool added)
    {
        if (catalog.Entity(entity.GetType()) is not { } map)
        {
            return;
        }
        var key = (map.EntityType, map.IdOf(entity));
        if (_tracked.GetValueOrDefault(key) is not { } tracked || tracked.Entity != entity)
        {
            _tracked[key] = new(map, entity, added ? null : map.Capture(entity));
        }
    }

    /// <summary>
    /// Called by persistence when a value owned by a tracked entity arrives after it from the same
    /// query, so the snapshot includes that value.
    /// </summary>
    public void Recapture(Type entityType, Guid id)
    {
        if (_tracked.GetValueOrDefault((entityType, id)) is { Before: not null } tracked)
        {
            tracked.Before = tracked.Map.Capture(tracked.Entity);
        }
    }

    /// <summary>Called by persistence when it stops tracking every entity.</summary>
    public void Forget() => _tracked.Clear();

    /// <summary>The recorded changes of the operation's resource, when persistence tracks it.</summary>
    internal IEnumerable<AuditFieldChange> Captured(
        AuditOperationDefinition operation,
        Guid? resourceId
    ) =>
        FindResource(operation, resourceId) is { } resource
            ? resource.Map.Changes(
                resource.Before,
                resource.Map.Capture(resource.Entity),
                operation
            )
            : [];

    /// <summary>The handler's reference, else the mapped one when the operation carries one.</summary>
    internal string? ReferenceOf(AuditOperationDefinition operation, Guid? resourceId) =>
        Reference
        ?? (
            operation.HasReference && FindResource(operation, resourceId) is { } resource
                ? resource.Map.ReferenceOf(resource.Entity)
                : null
        );

    /// <summary>After a success the current values are the saved ones and the next baseline.</summary>
    internal void Rebase()
    {
        foreach (var tracked in _tracked.Values)
        {
            tracked.Before = tracked.Map.Capture(tracked.Entity);
        }
    }

    internal void Clear()
    {
        _changes.Clear();
        ResourceId = null;
        Reference = null;
        WorkflowReference = null;
        Skipped = false;
    }

    private Tracked? FindResource(AuditOperationDefinition operation, Guid? resourceId) =>
        _tracked.Values.FirstOrDefault(tracked =>
            tracked.Map.ResourceType == operation.ResourceType
            && tracked.Map.IdOf(tracked.Entity) == resourceId
        );

    private Tracked? Find(object entity) =>
        catalog.Entity(entity.GetType()) is { } map
            ? _tracked.GetValueOrDefault((map.EntityType, map.IdOf(entity)))
            : null;

    private sealed class Tracked(AuditEntity map, object entity, object?[]? before)
    {
        public AuditEntity Map { get; } = map;

        public object Entity { get; } = entity;

        public object?[]? Before { get; set; } = before;
    }
}
