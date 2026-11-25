using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.CloseContract;

public sealed class CloseContractCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<CloseContractCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        CloseContractCommand request,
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
            if (contract.Status != ContractStatus.Active)
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            if (
                !DateRules.IsNotBefore(request.ActualEndDate, contract.StartDate)
                || !DateRules.IsNotBefore(request.ActualEndDate, contract.LatestMoveIn)
            )
            {
                return Result<Contract>.Failure(ContractErrors.EndDateInvalid());
            }

            var room = await context.Rooms.SingleAsync(
                candidate =>
                    candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
                token
            );
            // The Room is released only from a state this Contract put it in.
            var stopRenting =
                RoomStatusExtensions.FromCanonicalValue(request.RoomTarget) == RoomStatus.Inactive;
            if (stopRenting && room.Status != RoomStatus.Occupied)
            {
                return Result<Contract>.Failure(ContractErrors.RoomTargetInvalid());
            }

            var now = timeProvider.GetUtcNow();
            var roomOutcome = stopRenting
                ? room.ReleaseAndStopRenting()
                : room.ReleaseAfterContract();
            if (
                roomOutcome != LifecycleTransitionOutcome.Succeeded
                || contract.Close(
                    request.ActualEndDate,
                    request.Reason,
                    actorId,
                    BusinessCalendar.Today(now),
                    now
                ) != LifecycleTransitionOutcome.Succeeded
            )
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            // The deposit is not touched: it stays held, and no refund or deduction happens here.
            context.SetOriginalContractVersion(contract, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    contract.Id,
                    request.PropertyId,
                    [ContractAuditDefinitions.RoomTarget.Change(null, request.RoomTarget)],
                    businessReason: request.Reason.Trim()
                )
            );
            return Result<Contract>.Success(contract);
        }
    }
}
