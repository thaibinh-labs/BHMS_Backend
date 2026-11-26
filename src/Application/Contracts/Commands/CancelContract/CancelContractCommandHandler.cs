using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.CancelContract;

public sealed class CancelContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<CancelContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        CancelContractCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await ContractMutationAccess.LoadAsync(
            context,
            request.PropertyId,
            request.ContractId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(loaded.Error);
        }
        var contract = loaded.Value;
        if (contract.Version != request.Version)
        {
            return Result<ContractUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.ContractConcurrencyConflict
                )
            );
        }
        // An active Contract is closed, never cancelled.
        if (contract.Status is not (ContractStatus.Draft or ContractStatus.PendingSignature))
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        // Money was taken: there is no refund workflow, so the deposit goes first.
        if (
            await ContractMutationAccess.HasLiveDepositAsync(
                context,
                contract.Id,
                cancellationToken
            )
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.CancelBlockedByDeposit());
        }

        if (
            contract.Cancel(request.Reason, access.UserId, timeProvider.GetUtcNow())
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        context.SetOriginalVersion(contract, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                [],
                businessReason: request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }
}
