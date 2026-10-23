using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditLimits
{
    public const int ActorKindMaxLength = 32;
    public const int ActionMaxLength = 128;
    public const int CapabilityMaxLength = 128;
    public const int ResourceTypeMaxLength = 128;
    public const int OutcomeMaxLength = 32;
    public const int ReasonCodeMaxLength = 128;
    public const int BusinessReasonMaxLength = BusinessReasonRules.MaxLength;
    public const int ResourceReferenceMaxLength = 256;
    public const int WorkflowReferenceMaxLength = 128;
    public const int TraceIdMaxLength = 32;
}
