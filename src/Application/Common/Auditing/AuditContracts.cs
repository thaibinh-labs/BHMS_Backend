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
    public const string User = "User";
    public const string Property = "Property";
    public const string Building = "Building";
    public const string Floor = "Floor";
    public const string Room = "Room";
    public const string Tenant = "Tenant";
    public const string Contract = "Contract";
    public const string Meter = "Meter";
    public const string BillingPeriod = "BillingPeriod";
    public const string Service = "Service";
    public const string Invoice = "Invoice";
    public const string Payment = "Payment";
}

public sealed record AuditActorRole(string Name);

public sealed record AuditActorSnapshot(
    string Kind,
    Guid? Id,
    IReadOnlyCollection<AuditActorRole> Roles,
    IReadOnlyCollection<string> Capabilities
)
{
    public static AuditActorSnapshot System { get; } =
        new(AuditActorKind.System, null, Array.Empty<AuditActorRole>(), Array.Empty<string>());
}

public sealed record AuditFieldChange(string Name, string? Before, string? After);

public sealed record AuditEventDraft(
    AuditActorSnapshot Actor,
    string Action,
    string? RequiredCapability,
    string ResourceType,
    Guid? ResourceId,
    Guid? PropertyId,
    string? WorkflowReference,
    IReadOnlyCollection<AuditFieldChange> Changes,
    string? ReasonCode = null,
    string? BusinessReason = null,
    string? ResourceReference = null
);
