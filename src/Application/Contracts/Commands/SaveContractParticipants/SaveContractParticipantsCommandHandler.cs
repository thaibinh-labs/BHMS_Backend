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

            var eligibility = await CheckTenantsAsync(token);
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
            var overlap = await FindOverlapAsync(contract, token);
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

        // Members and Occupants are active Tenants linked here; the primary holder can be reached.
        async Task<Result> CheckTenantsAsync(CancellationToken token)
        {
            var ids = request
                .CoTenantIds.Concat(request.Occupants.Select(occupant => occupant.TenantId))
                .Append(request.PrimaryContractHolderTenantId)
                .Distinct()
                .ToList();
            var eligible = await context
                .Tenants.AsNoTracking()
                .Where(tenant =>
                    ids.Contains(tenant.Id)
                    && tenant.Status == TenantStatus.Active
                    && context.TenantPropertyLinks.Any(link =>
                        link.TenantId == tenant.Id
                        && link.PropertyId == request.PropertyId
                        && link.EndedAt == null
                    )
                )
                .Select(tenant => new
                {
                    tenant.Id,
                    HasContact = tenant.NormalizedPhone != null || tenant.Email != null,
                })
                .ToDictionaryAsync(tenant => tenant.Id, token);
            if (
                !eligible.TryGetValue(request.PrimaryContractHolderTenantId, out var holder)
                || !holder.HasContact
            )
            {
                return Result.Failure(ContractErrors.HolderNotEligible());
            }
            if (request.CoTenantIds.Any(id => !eligible.ContainsKey(id)))
            {
                return Result.Failure(
                    ContractErrors.ParticipantNotEligible(ContractFields.CoTenants)
                );
            }
            return request.Occupants.Any(occupant => !eligible.ContainsKey(occupant.TenantId))
                ? Result.Failure(ContractErrors.ParticipantNotEligible(ContractFields.Occupants))
                : Result.Success();
        }

        // Stays of the same Tenant under any other Contract that is not cancelled (BR-OCC-012).
        async Task<Result> FindOverlapAsync(Contract contract, CancellationToken token)
        {
            var tenantIds = request.Occupants.Select(occupant => occupant.TenantId).ToList();
            var others = await context
                .Occupancies.AsNoTracking()
                .Where(occupancy =>
                    tenantIds.Contains(occupancy.TenantId)
                    && occupancy.ContractId != contract.Id
                    && occupancy.Status != OccupancyStatus.Cancelled
                )
                .ToListAsync(token);
            foreach (var occupant in request.Occupants)
            {
                var start = occupant.PlannedStartDate ?? contract.StartDate;
                var conflict = others.FirstOrDefault(other =>
                    other.TenantId == occupant.TenantId && other.OverlapsWith(start, null)
                );
                if (conflict is null)
                {
                    continue;
                }
                var code = await context
                    .Contracts.AsNoTracking()
                    .Where(candidate =>
                        candidate.Id == conflict.ContractId
                        && candidate.PropertyId == request.PropertyId
                    )
                    .Select(candidate => candidate.Code)
                    .SingleOrDefaultAsync(token);
                return Result.Failure(ContractErrors.StayOverlap(code));
            }
            return Result.Success();
        }
    }
}
