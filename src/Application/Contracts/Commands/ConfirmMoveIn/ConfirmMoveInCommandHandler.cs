using AutoMapper;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;

public sealed class ConfirmMoveInCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    TimeProvider timeProvider
) : IRequestHandler<ConfirmMoveInCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        ConfirmMoveInCommand request,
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
        if (
            contract.Status != ContractStatus.Active
            || contract.Occupancies.All(stay => stay.Status != OccupancyStatus.Planned)
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        if (request.MoveInDate < contract.StartDate)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.MoveInDateInvalid());
        }

        var room = await context.Rooms.SingleAsync(
            candidate =>
                candidate.Id == contract.RoomId && candidate.PropertyId == contract.PropertyId,
            cancellationToken
        );
        if (room.Status != RoomStatus.PendingMoveIn)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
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
            cancellationToken
        );
        if (overlap.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(overlap.Error);
        }

        var now = timeProvider.GetUtcNow();
        var today = BusinessCalendar.Today(now);
        if (request.MoveInDate > today)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.MoveInDateInvalid());
        }
        var handover = await HandoverReadings.RecordAsync(
            context,
            contract.PropertyId,
            contract.Id,
            contract.RoomId,
            moveIn: true,
            request.MoveInDate,
            request.Readings,
            today,
            cancellationToken
        );
        if (handover.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(handover.Error);
        }
        if (
            contract.ConfirmMoveIn(request.MoveInDate, today, now)
                != LifecycleTransitionOutcome.Succeeded
            || room.ConfirmOccupied() != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        context.SetOriginalVersion(contract, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }
}
