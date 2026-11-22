using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.VoidDeposit;

public sealed class VoidDepositCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<VoidDepositCommand, Result<DepositRecordedDto>>
{
    public Task<Result<DepositRecordedDto>> Handle(
        VoidDepositCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<DepositRecordedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<ContractDeposit, Result<DepositRecordedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            deposit =>
                Result<DepositRecordedDto>.Success(
                    new DepositRecordedDto(
                        deposit.Id,
                        deposit.ContractId,
                        deposit.Status.ToCanonicalValue()
                    )
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<ContractDeposit>> MutateAsync(
            MutationAttempt attempt,
            CancellationToken token
        )
        {
            var access = await ContractMutationAccess.AuthorizeAsync(
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.ContractId,
                Capabilities.DepositRecord,
                token
            );
            if (access.IsFailure)
            {
                return Result<ContractDeposit>.Failure(access.Error);
            }
            var loaded = await ContractMutationAccess.LoadAsync(
                context,
                request.PropertyId,
                request.ContractId,
                token,
                withParticipants: false
            );
            if (loaded.IsFailure)
            {
                return Result<ContractDeposit>.Failure(loaded.Error);
            }
            // Only before activation: a held deposit is never voided (BR-DEPOSIT-008).
            if (
                loaded.Value.Status is not (ContractStatus.Draft or ContractStatus.PendingSignature)
            )
            {
                return Result<ContractDeposit>.Failure(ContractErrors.Lifecycle());
            }
            var deposit = await context.ContractDeposits.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.DepositId && candidate.ContractId == loaded.Value.Id,
                token
            );
            if (deposit is null)
            {
                return Result<ContractDeposit>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Deposit,
                        request.DepositId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            var outcome = deposit.Void(request.Reason, actorId, timeProvider.GetUtcNow());
            if (outcome != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<ContractDeposit>.Failure(ContractErrors.Lifecycle());
            }
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    loaded.Value.Id,
                    request.PropertyId,
                    [],
                    businessReason: request.Reason.Trim()
                )
            );
            return Result<ContractDeposit>.Success(deposit);
        }
    }
}
