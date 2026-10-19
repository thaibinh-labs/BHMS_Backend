namespace BHMS_Backend.Application.Common.Auditing;

public sealed record AuditOption(string Code, string Label);

public sealed record AuditFilterOptions(
    IReadOnlyList<AuditOption> Actions,
    IReadOnlyList<AuditOption> ResourceTypes,
    IReadOnlyList<AuditOption> Outcomes,
    IReadOnlyList<AuditOption> ActorKinds
);
