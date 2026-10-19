namespace BHMS_Backend.Application.Properties.Auditing;

public sealed record PropertyDetailsAuditSnapshot(
    string Name,
    string? Address,
    string? Description
);
