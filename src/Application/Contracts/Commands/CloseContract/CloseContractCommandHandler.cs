using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.CloseContract;

public sealed class CloseContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<CloseContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        CloseContractCommand request,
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
        if (contract.Status != ContractStatus.Active)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        if (
            !DateRules.IsNotBefore(request.ActualEndDate, contract.StartDate)
            || !DateRules.IsNotBefore(request.ActualEndDate, contract.LatestMoveIn)
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.EndDateInvalid());
        }

        var room = await context.Rooms.SingleAsync(
            candidate =>
                candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
            cancellationToken
        );
        // The Room is released only from a state this Contract put it in.
        var stopRenting =
            RoomStatusExtensions.FromCanonicalValue(request.RoomTarget) == RoomStatus.Inactive;
        if (stopRenting && room.Status != RoomStatus.Occupied)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.RoomTargetInvalid());
        }

        var now = timeProvider.GetUtcNow();
        var roomOutcome = stopRenting ? room.ReleaseAndStopRenting() : room.ReleaseAfterContract();
        if (
            roomOutcome != LifecycleTransitionOutcome.Succeeded
            || contract.Close(
                request.ActualEndDate,
                request.Reason,
                access.UserId,
                BusinessCalendar.Today(now),
                now
            ) != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        // The deposit is not touched: it stays held, and no refund or deduction happens here.
        context.SetOriginalVersion(contract, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                [ContractAuditDefinitions.RoomTarget.Change(null, request.RoomTarget)],
                businessReason: request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }
}
