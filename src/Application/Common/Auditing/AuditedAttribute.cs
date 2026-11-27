namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>
/// Marks a command whose outcome the pipeline audits under <see cref="Action"/>. The resource id,
/// Property and business reason are read from the command's <c>&lt;ResourceType&gt;Id</c>,
/// <c>PropertyId</c> and <c>Reason</c> properties.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AuditedAttribute(string action) : Attribute
{
    public string Action { get; } = action;

    /// <summary>The action recorded when the command's <c>Reactivate</c> flag is set.</summary>
    public string? Reactivation { get; set; }

    /// <summary>The resource is the signed-in user's own account, named by the actor id.</summary>
    public bool ResourceIsActor { get; set; }
}
