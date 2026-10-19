using System.Diagnostics;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Application.Common.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.Common.Behaviours;

public sealed class LoggingBehaviour<TRequest, TResponse>(
    ILogger<TRequest> logger,
    IUser user,
    IOptions<UseCaseObservabilityOptions> options
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        var useCase = typeof(TRequest).Name;
        var actorId = user.Id?.ToString("D") ?? string.Empty;
        var workflowId = request is IWorkflowRequest correlatedRequest
            ? correlatedRequest.WorkflowId
            : string.Empty;

        using var activity = ApplicationObservability.ActivitySource.StartActivity(
            $"use_case {useCase}",
            ActivityKind.Internal
        );

        activity?.SetTag(ApplicationObservability.UseCaseTag, useCase);
        if (!string.IsNullOrEmpty(actorId))
        {
            activity?.SetTag(ApplicationObservability.ActorIdTag, actorId);
        }

        if (!string.IsNullOrEmpty(workflowId))
        {
            activity?.SetTag(ApplicationObservability.WorkflowIdTag, workflowId);
        }

        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            var response = await next(cancellationToken);
            Complete(
                useCase,
                actorId,
                workflowId,
                response is IApplicationResult { IsFailure: true }
                    ? UseCaseOutcome.Rejected
                    : UseCaseOutcome.Succeeded,
                startedAt,
                activity,
                exceptionType: null
            );
            return response;
        }
        catch (Exception exception)
        {
            var outcome = Classify(exception, cancellationToken);
            Complete(
                useCase,
                actorId,
                workflowId,
                outcome,
                startedAt,
                activity,
                exception.GetType().Name
            );
            throw;
        }
    }

    private void Complete(
        string useCase,
        string actorId,
        string workflowId,
        string outcome,
        long startedAt,
        Activity? activity,
        string? exceptionType
    )
    {
        var durationMilliseconds = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        var traceId = CorrelationContext.TraceId;

        activity?.SetTag(ApplicationObservability.OutcomeTag, outcome);

        if (exceptionType is null)
        {
            activity?.SetStatus(
                outcome == UseCaseOutcome.Succeeded
                    ? ActivityStatusCode.Ok
                    : ActivityStatusCode.Unset
            );
            logger.UseCaseCompleted(
                useCase,
                actorId,
                traceId,
                workflowId,
                outcome,
                durationMilliseconds
            );
        }
        else
        {
            activity?.SetTag(ApplicationObservability.ErrorTypeTag, exceptionType);
            activity?.SetStatus(
                outcome == UseCaseOutcome.Failed
                    ? ActivityStatusCode.Error
                    : ActivityStatusCode.Unset
            );

            if (outcome == UseCaseOutcome.Failed)
            {
                logger.UseCaseFailed(
                    useCase,
                    actorId,
                    traceId,
                    workflowId,
                    outcome,
                    durationMilliseconds,
                    exceptionType
                );
            }
            else
            {
                logger.UseCaseCompleted(
                    useCase,
                    actorId,
                    traceId,
                    workflowId,
                    outcome,
                    durationMilliseconds
                );
            }
        }

        ApplicationObservability.Record(useCase, outcome, durationMilliseconds);

        if (durationMilliseconds > options.Value.SlowRequestThresholdMilliseconds)
        {
            logger.SlowUseCase(
                useCase,
                actorId,
                traceId,
                workflowId,
                outcome,
                durationMilliseconds,
                options.Value.SlowRequestThresholdMilliseconds
            );
        }
    }

    private static string Classify(Exception exception, CancellationToken cancellationToken) =>
        exception switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested =>
                UseCaseOutcome.Canceled,
            _ => UseCaseOutcome.Failed,
        };
}
