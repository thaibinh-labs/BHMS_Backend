using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.ActivateContract;

public sealed class ActivateContractCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<ActivateContractCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        ActivateContractCommand request,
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
            // Two activations of one Room race; the unique index lets only one commit.
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.ContractOneActivePerRoom
                )
                    ? ContractErrors.RoomNotAvailable()
                    : null,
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
            if (contract.Status != ContractStatus.PendingSignature)
            {
                return Result<Contract>.Failure(ContractErrors.Lifecycle());
            }
            if (request.SignedOn < contract.StartDate)
            {
                return Result<Contract>.Failure(ContractErrors.SignedDateInvalid());
            }
            if (request.MoveInDate is { } moveIn && moveIn < contract.StartDate)
            {
                return Result<Contract>.Failure(ContractErrors.MoveInDateInvalid());
            }

            // The Room and the deposit are tracked: they change in this same transaction, and the
            // Room version is the expected-status check that lets one of two activations win.
            var room = await context.Rooms.SingleAsync(
                candidate =>
                    candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
                token
            );
            var deposit = await context.ContractDeposits.SingleOrDefaultAsync(
                candidate =>
                    candidate.ContractId == contract.Id && candidate.Status != DepositStatus.Voided,
                token
            );
            var blockers = await ContractActivationCheck.EvaluateAsync(
                context,
                contract,
                room,
                deposit,
                request.MoveInDate,
                token
            );
            if (blockers.Count > 0)
            {
                return Result<Contract>.Failure(blockers[0].Error);
            }

            var now = timeProvider.GetUtcNow();
            contract.Activate(
                request.SignedOn,
                actorId,
                request.MoveInDate,
                BusinessCalendar.Today(now),
                now
            );
            deposit?.Hold(now);
            var roomOutcome = request.MoveInDate is null
                ? room.BeginMoveIn()
                : room.ConfirmOccupied();
            if (roomOutcome != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Contract>.Failure(ContractErrors.RoomNotAvailable());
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
