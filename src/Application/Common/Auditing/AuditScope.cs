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
}

public sealed class AuditScope : IAuditScope
{
    private readonly List<AuditFieldChange> _changes = [];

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

    internal void Clear()
    {
        _changes.Clear();
        ResourceId = null;
        Reference = null;
        WorkflowReference = null;
        Skipped = false;
    }
}
