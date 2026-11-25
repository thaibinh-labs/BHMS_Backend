using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.SubmitContract;

public sealed class SubmitContractCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<SubmitContractCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        SubmitContractCommand request,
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
            if (contract.Status != ContractStatus.Draft)
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            var missing = contract.Terms.MissingForSubmit();
            if (missing.Count > 0)
            {
                return Result<Contract>.Failure(ContractErrors.SubmitIncomplete(missing));
            }
            // The Room and the holder may have changed since the draft was saved.
            var room = await ContractMutationAccess.LoadRentableRoomAsync(
                context,
                request.PropertyId,
                contract.RoomId,
                token
            );
            if (room.IsFailure)
            {
                return Result<Contract>.Failure(room.Error);
            }
            var holder = await ContractMutationAccess.CheckHolderAsync(
                context,
                request.PropertyId,
                contract.PrimaryHolder!.TenantId,
                token
            );
            if (holder.IsFailure)
            {
                return Result<Contract>.Failure(holder.Error);
            }

            contract.Submit(timeProvider.GetUtcNow());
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
