namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditOutcome
{
    public const string Succeeded = "Succeeded";
    public const string Denied = "Denied";
}

public static class AuditActorKind
{
    public const string System = "System";
    public const string User = "User";
}

public static class AuditResourceType
{
    public const string Role = "Role";
    public const string User = "User";
}

public sealed record AuditActorRole(string Id, string Name);

public sealed record AuditActorSnapshot(
    string Kind,
    string? Id,
    IReadOnlyCollection<AuditActorRole> Roles,
    IReadOnlyCollection<string> Capabilities)
{
    public static AuditActorSnapshot System { get; } = new(
        AuditActorKind.System,
        null,
        Array.Empty<AuditActorRole>(),
        Array.Empty<string>());
}

public sealed record AuditFieldChange(
    string Name,
    string? Before,
    string? After);

public sealed record AuditEventDraft(
    AuditActorSnapshot Actor,
    string Action,
    string? RequiredCapability,
    string ResourceType,
    string? ResourceId,
    string? PropertyId,
    string? WorkflowReference,
    IReadOnlyCollection<AuditFieldChange> Changes,
    string? ReasonCode = null);
