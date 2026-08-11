namespace BHMS_Backend.Application.Common.Observability;

public sealed class UseCaseObservabilityOptions
{
    public const string SectionName = "Observability:UseCases";

    public int SlowRequestThresholdMilliseconds { get; set; } = 500;
}
