using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Behaviours;

/// <summary>
/// Runs a transactional command in one Serializable transaction with one attempt. A successful
/// result is saved and committed; anything else rolls back. A write conflict returns 409 and a
/// named unique-constraint violation returns the command's duplicate error. A business rejection
/// that carries a reason code is audited as denied after the rollback. Files the command released
/// or wrote are deleted once the outcome is known.
/// </summary>
public sealed class TransactionBehaviour<TRequest, TResponse>(
    IApplicationDbContext context,
    IDatabaseExceptionClassifier databaseExceptions,
    IAuditService auditService,
    AuditRecorder recorder,
    ICurrentAccess currentAccess,
    IFileStore files,
    PendingFileDeletes pendingFiles,
    IMutationCommitHook? commitHook = null
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IApplicationResult<TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (request is not ITransactionalRequest command)
        {
            return await next(cancellationToken);
        }

        var audited = recorder.IsAudited(request);
        recorder.Reset();
        TResponse response;
        var committed = false;
        var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        try
        {
            try
            {
                response = await next(cancellationToken);
                if (response.IsSuccess)
                {
                    if (audited)
                    {
                        recorder.Succeeded(request);
                    }
                    await context.SaveChangesAsync(cancellationToken);
                    if (commitHook is not null)
                    {
                        await commitHook.BeforeCommitAsync(cancellationToken);
                    }
                    await transaction.CommitAsync(cancellationToken);
                    committed = true;
                }
            }
            catch (Exception exception) when (Translate(command, exception) is { } error)
            {
                response = TResponse.Failure(error);
            }
        }
        finally
        {
            if (!committed)
            {
                await RollbackAsync(transaction);
            }
            await transaction.DisposeAsync();
            if (!committed)
            {
                context.ClearTracking();
            }
            if (pendingFiles.For(committed) is { Count: > 0 } keys)
            {
                await files.DeleteAfterCommitAsync(keys, CancellationToken.None);
            }
        }
        if (response.IsFailure && response.Error.DenialReasonCode is { } reason)
        {
            if (audited)
            {
                await recorder.Denied(request, reason, cancellationToken);
                return response;
            }
            if (request is not IAuditedRequest legacy)
            {
                throw new InvalidOperationException(
                    "A business rejection with a reason code requires an audited request."
                );
            }
            await auditService.WriteDeniedAsync(
                AuditEventFactory.Denied(
                    legacy.AuditOperation,
                    currentAccess.AuditActor,
                    legacy.AuditResourceIsActor ? currentAccess.UserId : legacy.AuditResourceId,
                    legacy.AuditPropertyId,
                    reason,
                    legacy.AuditWorkflowReference
                ),
                cancellationToken
            );
        }
        return response;
    }

    private ApplicationError? Translate(ITransactionalRequest command, Exception exception)
    {
        if (
            databaseExceptions.IsOptimisticConcurrency(exception)
            || databaseExceptions.IsSerializationFailure(exception)
            || databaseExceptions.IsDeadlock(exception)
        )
        {
            return ApplicationErrors.Concurrency();
        }
        foreach (var (constraint, error) in command.UniqueConstraints)
        {
            if (databaseExceptions.IsUniqueConstraintViolation(exception, constraint))
            {
                return error();
            }
        }
        return null;
    }

    private static async Task RollbackAsync(IApplicationTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch
        {
            // Nothing was committed, so a failed rollback (often on a broken connection) loses no
            // data; it must not hide the failure that is already being returned or thrown.
        }
    }
}
