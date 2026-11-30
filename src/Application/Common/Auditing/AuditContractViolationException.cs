namespace BHMS_Backend.Application.Common.Auditing;

public enum AuditContractViolationKind
{
    UnknownOperation,
    Metadata,
    Fields,
    Value,
}

public sealed class AuditContractViolationException(AuditContractViolationKind kind)
    : InvalidOperationException("The audit event does not match its registered contract.")
{
    public AuditContractViolationKind Kind { get; } = kind;
}
