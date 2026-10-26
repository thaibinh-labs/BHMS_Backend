namespace BHMS_Backend.Application.Audit;

public sealed record AuditIdentityKey(string ResourceType, Guid ResourceId, Guid? PropertyId);

public sealed record AuditIdentityBatch(
    IReadOnlySet<Guid> PropertyIds,
    IReadOnlySet<AuditIdentityKey> Targets
);

public sealed record AuditIdentityResult(
    IReadOnlyDictionary<Guid, AuditCurrentIdentityDto> Properties,
    IReadOnlyDictionary<AuditIdentityKey, AuditCurrentIdentityDto> Resources
);
