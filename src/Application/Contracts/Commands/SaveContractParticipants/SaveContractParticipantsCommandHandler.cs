using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;

public sealed class SaveContractParticipantsCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<SaveContractParticipantsCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        SaveContractParticipantsCommand request,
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
        if (contract.Status != ContractStatus.Draft)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.Lifecycle());
        }
        if (
            request.Occupants.Any(occupant =>
                occupant.PlannedStartDate is { } start && start < contract.StartDate
            )
        )
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.OccupantStartBeforeContract());
        }

        var eligibility = await ContractParticipantRules.CheckEligibilityAsync(
            context,
            request.PropertyId,
            request.PrimaryContractHolderTenantId,
            request.CoTenantIds,
            request.Occupants.Select(occupant => occupant.TenantId).ToList(),
            cancellationToken
        );
        if (eligibility.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(eligibility.Error);
        }
        var room = await context
            .Rooms.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == contract.RoomId, cancellationToken);
        if (request.Occupants.Count > room.Capacity)
        {
            return Result<ContractUpdatedDto>.Failure(
                ContractErrors.CapacityExceeded(room.Capacity)
            );
        }
        var overlap = await ContractParticipantRules.CheckOverlapAsync(
            context,
            request.PropertyId,
            contract.Id,
            request
                .Occupants.Select(occupant => new ContractParticipantRules.Stay(
                    occupant.TenantId,
                    occupant.PlannedStartDate ?? contract.StartDate
                ))
                .ToList(),
            cancellationToken
        );
        if (overlap.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(overlap.Error);
        }

        contract.ReplaceParticipants(
            request.PrimaryContractHolderTenantId,
            request.CoTenantIds,
            request
                .Occupants.Select(occupant => new PlannedOccupant(
                    occupant.TenantId,
                    occupant.PlannedStartDate
                ))
                .ToList(),
            timeProvider.GetUtcNow(),
            out var changes
        );
        if (!changes.Changed)
        {
            // Nothing differs: keep the version and write no audit.
            // Saved here so the response carries the new version.
            await context.SaveChangesAsync(cancellationToken);
            return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
        }
        // The participants are locked once a deposit stands. Only a change
        // is refused; the tracked edits are dropped before the failure is returned.
        if (
            await ContractMutationAccess.HasLiveDepositAsync(
                context,
                contract.Id,
                cancellationToken
            )
        )
        {
            context.ClearTracking();
            return Result<ContractUpdatedDto>.Failure(
                ContractErrors.FieldsLocked([ContractFields.Participants])
            );
        }
        context.ContractMembers.AddRange(changes.AddedMembers);
        context.ContractMembers.RemoveRange(changes.RemovedMembers);
        context.Occupancies.AddRange(changes.AddedOccupancies);
        context.Occupancies.RemoveRange(changes.RemovedOccupancies);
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
