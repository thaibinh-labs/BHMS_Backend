using System.Runtime.ExceptionServices;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Persistence;

public sealed class MutationExecutor(
    IApplicationDbContext context,
    IDatabaseExceptionClassifier databaseExceptions,
    IAuditService auditService,
    IMutationCommitHook? commitHook = null
)
{
    private int _executing;

    public async Task<TOutcome> ExecuteAsync<TState, TOutcome>(
        MutationExecution<TState, TOutcome> execution,
        CancellationToken cancellationToken
    )
        where TOutcome : IApplicationResult<TOutcome>
    {
        ArgumentNullException.ThrowIfNull(execution);
        if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
        {
            throw new InvalidOperationException("A mutation is already executing in this scope.");
        }

        try
        {
            var maxAttempts = execution.Profile == MutationProfile.Properties ? 1 : 3;
            for (var number = 1; number <= maxAttempts; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attempt = new MutationAttempt(number);
                var transaction = await context.BeginSerializableTransactionAsync(
                    cancellationToken
                );
                Result<TState>? result = null;
                Exception? failure = null;
                var committed = false;
                try
                {
                    result = await execution.ExecuteAsync(attempt, cancellationToken);
                    if (result.IsSuccess)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await context.SaveChangesAsync(cancellationToken);
                        if (commitHook is not null)
                        {
                            await commitHook.BeforeCommitAsync(cancellationToken);
                        }
                        cancellationToken.ThrowIfCancellationRequested();
                        await transaction.CommitAsync(cancellationToken);
                        committed = true;
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    // Cleanup is outside failure classification: its faults must never replay work.
                    try
                    {
                        if (!committed)
                        {
                            await transaction.RollbackAsync(CancellationToken.None);
                        }
                    }
                    catch when (failure is not null)
                    {
                        // A rollback that fails after the attempt already failed (often on the same
                        // broken connection) must not replace the original, classifiable failure.
                    }
                    finally
                    {
                        try
                        {
                            await transaction.DisposeAsync();
                        }
                        finally
                        {
                            if (!committed)
                            {
                                context.ClearTracking();
                            }
                        }
                    }
                }

                if (committed)
                {
                    var outcome = execution.Complete(result!.Value);
                    if (outcome.IsFailure)
                    {
                        throw new InvalidOperationException(
                            "A committed mutation must project a successful outcome."
                        );
                    }
                    return outcome;
                }

                if (failure is OperationCanceledException or AuditContractViolationException)
                {
                    ExceptionDispatchInfo.Throw(failure);
                }
                cancellationToken.ThrowIfCancellationRequested();

                ApplicationError error;
                if (failure is not null)
                {
                    if (databaseExceptions.IsOptimisticConcurrency(failure))
                    {
                        return TOutcome.Failure(MutationAttempt.ConcurrencyError());
                    }
                    if (
                        databaseExceptions.IsSerializationFailure(failure)
                        || databaseExceptions.IsDeadlock(failure)
                    )
                    {
                        if (number < maxAttempts)
                        {
                            continue;
                        }
                        return TOutcome.Failure(MutationAttempt.ConcurrencyError());
                    }

                    var translated = execution.TranslateConstraint?.Invoke(failure);
                    if (translated is null)
                    {
                        ExceptionDispatchInfo.Throw(failure);
                    }
                    if (translated.Kind != ApplicationErrorKind.Duplicate)
                    {
                        throw new InvalidOperationException(
                            "A named constraint must translate to a duplicate business key."
                        );
                    }
                    error = translated;
                }
                else
                {
                    error = result!.Error;
                    if (
                        error.Kind == ApplicationErrorKind.Concurrency
                        && !attempt.IsStaleRevision(error)
                    )
                    {
                        return TOutcome.Failure(MutationAttempt.ConcurrencyError());
                    }
                }

                if (error.DenialReasonCode is { } reason)
                {
                    var denial = execution.PrepareDenialAsync is null
                        ? null
                        : await execution.PrepareDenialAsync(attempt, error, cancellationToken);
                    if (denial is null || denial.ReasonCode != reason)
                    {
                        throw new InvalidOperationException(
                            "A business rejection requires a matching denied audit draft."
                        );
                    }
                    await auditService.WriteDeniedAsync(denial, cancellationToken);
                }
                return TOutcome.Failure(error);
            }
            throw new InvalidOperationException("Mutation attempt loop exited unexpectedly.");
        }
        finally
        {
            Volatile.Write(ref _executing, 0);
        }
    }
}
