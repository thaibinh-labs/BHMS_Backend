using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties;

internal static class PropertyMutationRejection
{
    internal static async Task<Result<T>> RejectAsync<T>(
        IApplicationDbContext context,
        IApplicationTransaction transaction,
        IAuditService auditService,
        ApplicationError error,
        CancellationToken cancellationToken,
        AuditEventDraft? denial = null
    )
    {
        await RollbackAsync(context, transaction, cancellationToken);
        if (denial is not null)
        {
            await auditService.WriteDeniedAsync(denial, cancellationToken);
        }

        return Result<T>.Failure(error);
    }

    internal static async Task RollbackAsync(
        IApplicationDbContext context,
        IApplicationTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        await transaction.RollbackAsync(cancellationToken);
        await transaction.DisposeAsync();
        context.ClearTracking();
    }
}
