using AutoMapper;
using BHMS_Backend.Application.Billing.Readings;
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
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<ActivateContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        ActivateContractCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context
            .Contracts.WithParticipants()
            .FindInPropertyAsync(request.PropertyId, request.ContractId, cancellationToken);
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
        var today = BusinessCalendar.Today(now);
        var handover = await RecordMoveInAsync(request, contract, today, cancellationToken);
        if (handover.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(handover.Error);
        }
        contract.Activate(request.SignedOn, access.UserId, request.MoveInDate, today, now);
        deposit?.Hold(now);
        var roomOutcome = request.MoveInDate is null ? room.BeginMoveIn() : room.ConfirmOccupied();
        if (roomOutcome != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.RoomNotAvailable());
        }
        context.SetOriginalVersion(contract, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }

    private Task<Result> RecordMoveInAsync(
        ActivateContractCommand request,
        Contract contract,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        if (request.MoveInDate is not { } moveIn)
        {
            return Task.FromResult(
                request.Readings is { Count: > 0 }
                    ? Result.Failure(ContractErrors.ReadingsNotExpected())
                    : Result.Success()
            );
        }
        return moveIn > today
            ? Task.FromResult(Result.Failure(ContractErrors.MoveInDateInvalid()))
            : HandoverReadings.RecordAsync(
                context,
                contract.PropertyId,
                contract.Id,
                contract.RoomId,
                moveIn: true,
                moveIn,
                request.Readings,
                today,
                cancellationToken
            );
    }
}
