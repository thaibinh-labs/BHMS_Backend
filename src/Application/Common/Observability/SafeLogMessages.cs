using BHMS_Backend.Application.Common.Auditing;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Application.Common.Observability;

internal static partial class SafeLogMessages
{
    [LoggerMessage(
        EventId = 1000,
        Level = LogLevel.Information,
        Message = "Use case {UseCase} completed with outcome {Outcome} in {DurationMilliseconds} ms. ActorId={ActorId} TraceId={TraceId} WorkflowId={WorkflowId}"
    )]
    internal static partial void UseCaseCompleted(
        this ILogger logger,
        string useCase,
        string actorId,
        string traceId,
        string workflowId,
        string outcome,
        double durationMilliseconds
    );

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Error,
        Message = "Use case {UseCase} failed with outcome {Outcome} in {DurationMilliseconds} ms. ActorId={ActorId} TraceId={TraceId} WorkflowId={WorkflowId} ExceptionType={ExceptionType}"
    )]
    internal static partial void UseCaseFailed(
        this ILogger logger,
        string useCase,
        string actorId,
        string traceId,
        string workflowId,
        string outcome,
        double durationMilliseconds,
        string exceptionType
    );

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Warning,
        Message = "Slow use case {UseCase}: {DurationMilliseconds} ms exceeded {ThresholdMilliseconds} ms. Outcome={Outcome} ActorId={ActorId} TraceId={TraceId} WorkflowId={WorkflowId}"
    )]
    internal static partial void SlowUseCase(
        this ILogger logger,
        string useCase,
        string actorId,
        string traceId,
        string workflowId,
        string outcome,
        double durationMilliseconds,
        int thresholdMilliseconds
    );

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Error,
        Message = "Audit contract violation: {ViolationKind}"
    )]
    internal static partial void AuditContractViolation(
        this ILogger logger,
        AuditContractViolationKind violationKind
    );
}
