using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace BHMS_Backend.Application.Common.Observability;

public static class ApplicationObservability
{
    public const string SourceName = "BHMS_Backend.Application";
    public const string UseCaseTag = "bhms.use_case";
    public const string ActorIdTag = "bhms.actor.id";
    public const string WorkflowIdTag = "bhms.workflow.id";
    public const string OutcomeTag = "bhms.outcome";
    public const string ErrorTypeTag = "error.type";

    public static readonly ActivitySource ActivitySource = new(SourceName);

    private static readonly Meter Meter = new(SourceName);
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(
        "bhms.application.use_case.duration",
        unit: "ms",
        description: "Application use-case duration.");
    private static readonly Counter<long> Completed = Meter.CreateCounter<long>(
        "bhms.application.use_case.completed",
        unit: "{use_case}",
        description: "Completed application use cases grouped by outcome.");

    internal static void Record(string useCase, string outcome, double durationMilliseconds)
    {
        var tags = new TagList
        {
            { UseCaseTag, useCase },
            { OutcomeTag, outcome },
        };

        Duration.Record(durationMilliseconds, tags);
        Completed.Add(1, tags);
    }
}
