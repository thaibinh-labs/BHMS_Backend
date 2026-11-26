using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.ActivateContract;

public sealed class ActivateContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<ActivateContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        ActivateContractCommand request,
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
        if (contract.Status != ContractStatus.PendingSignature)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        if (request.SignedOn < contract.StartDate)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.SignedDateInvalid());
        }
        if (request.MoveInDate is { } moveIn && moveIn < contract.StartDate)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.MoveInDateInvalid());
        }

        // The Room and the deposit are tracked: they change in this same transaction, and the
        // Room version is the expected-status check that lets one of two activations win.
        var room = await context.Rooms.SingleAsync(
            candidate =>
                candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
            cancellationToken
        );
        var deposit = await context.ContractDeposits.SingleOrDefaultAsync(
            candidate =>
                candidate.ContractId == contract.Id && candidate.Status != DepositStatus.Voided,
            cancellationToken
        );
        var blockers = await ContractActivationCheck.EvaluateAsync(
            context,
            contract,
            room,
            deposit,
            request.MoveInDate,
            cancellationToken
        );
        if (blockers.Count > 0)
        {
            return Result<ContractUpdatedDto>.Failure(blockers[0].Error);
        }

        var now = timeProvider.GetUtcNow();
        contract.Activate(
            request.SignedOn,
            access.UserId,
            request.MoveInDate,
            BusinessCalendar.Today(now),
            now
        );
        deposit?.Hold(now);
        var roomOutcome = request.MoveInDate is null ? room.BeginMoveIn() : room.ConfirmOccupied();
        if (roomOutcome != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.RoomNotAvailable());
        }
        context.SetOriginalVersion(contract, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                []
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }
}
