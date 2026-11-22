using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.ReviseContract;

public sealed class ReviseContractCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<ReviseContractCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        ReviseContractCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<ContractUpdatedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Contract, Result<ContractUpdatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            contract =>
                Result<ContractUpdatedDto>.Success(
                    new ContractUpdatedDto(
                        contract.Id,
                        contract.PropertyId,
                        contract.Code,
                        contract.Status.ToCanonicalValue(),
                        contract.Version
                    )
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Contract>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var access = await ContractMutationAccess.AuthorizeAsync(
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.ContractId,
                Capabilities.ContractManage,
                token
            );
            if (access.IsFailure)
            {
                return Result<Contract>.Failure(access.Error);
            }
            var loaded = await ContractMutationAccess.LoadAsync(
                context,
                request.PropertyId,
                request.ContractId,
                token
            );
            if (loaded.IsFailure)
            {
                return loaded;
            }
            var contract = loaded.Value;
            if (contract.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Contract>(
                    AuditReasonCode.ContractConcurrencyConflict
                );
            }
            if (contract.Revise(timeProvider.GetUtcNow()) != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            context.SetOriginalContractVersion(contract, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    contract.Id,
                    request.PropertyId,
                    []
                )
            );
            return Result<Contract>.Success(contract);
        }
    }
}
