using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;

public sealed class ConfirmMoveInCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<ConfirmMoveInCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        ConfirmMoveInCommand request,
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
            if (
                contract.Status != ContractStatus.Active
                || contract.Occupancies.All(stay => stay.Status != OccupancyStatus.Planned)
            )
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            if (request.MoveInDate < contract.StartDate)
            {
                return Result<Contract>.Failure(ContractErrors.MoveInDateInvalid());
            }

            var room = await context.Rooms.SingleAsync(
                candidate =>
                    candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
                token
            );
            if (room.Status != RoomStatus.PendingMoveIn)
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            // The stays now start on the real day, so they are checked against other stays again.
            var overlap = await ContractParticipantRules.CheckOverlapAsync(
                context,
                contract.PropertyId,
                contract.Id,
                contract
                    .Occupancies.Where(stay => stay.Status == OccupancyStatus.Planned)
                    .Select(stay => new ContractParticipantRules.Stay(
                        stay.TenantId,
                        request.MoveInDate
                    ))
                    .ToList(),
                token
            );
            if (overlap.IsFailure)
            {
                return Result<Contract>.Failure(overlap.Error);
            }

            var now = timeProvider.GetUtcNow();
            if (
                contract.ConfirmMoveIn(request.MoveInDate, BusinessCalendar.Today(now), now)
                    != LifecycleTransitionOutcome.Succeeded
                || room.ConfirmOccupied() != LifecycleTransitionOutcome.Succeeded
            )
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
