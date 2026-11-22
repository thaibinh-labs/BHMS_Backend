using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;

public sealed class SaveContractParticipantsCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<SaveContractParticipantsCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        SaveContractParticipantsCommand request,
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
            if (
                request.Occupants.Any(occupant =>
                    occupant.PlannedStartDate is { } start && start < contract.StartDate
                )
            )
            {
                return Result<Contract>.Failure(ContractErrors.OccupantStartBeforeContract());
            }

            var eligibility = await ContractParticipantRules.CheckEligibilityAsync(
                context,
                request.PropertyId,
                request.PrimaryContractHolderTenantId,
                request.CoTenantIds,
                request.Occupants.Select(occupant => occupant.TenantId).ToList(),
                token
            );
            if (eligibility.IsFailure)
            {
                return Result<Contract>.Failure(eligibility.Error);
            }
            var room = await context
                .Rooms.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == contract.RoomId, token);
            if (request.Occupants.Count > room.Capacity)
            {
                return Result<Contract>.Failure(ContractErrors.CapacityExceeded(room.Capacity));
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
                token
            );
            if (overlap.IsFailure)
            {
                return Result<Contract>.Failure(overlap.Error);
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
                return Result<Contract>.Success(contract);
            }
            // The participants are locked once a deposit stands (BR-CONTRACT-012). Only a change
            // is refused; the tracked edits are dropped before the failure is returned.
            if (await ContractMutationAccess.HasLiveDepositAsync(context, contract.Id, token))
            {
                context.ClearTracking();
                return Result<Contract>.Failure(
                    ContractErrors.FieldsLocked([ContractFields.Participants])
                );
            }
            context.ContractMembers.AddRange(changes.AddedMembers);
            context.ContractMembers.RemoveRange(changes.RemovedMembers);
            context.Occupancies.AddRange(changes.AddedOccupancies);
            context.Occupancies.RemoveRange(changes.RemovedOccupancies);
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
