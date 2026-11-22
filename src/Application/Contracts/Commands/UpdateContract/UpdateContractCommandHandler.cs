using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.UpdateContract;

public sealed class UpdateContractCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<UpdateContractCommand, Result<ContractUpdatedDto>>
{
    public Task<Result<ContractUpdatedDto>> Handle(
        UpdateContractCommand request,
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
            if (request.RoomId != contract.RoomId)
            {
                var room = await ContractMutationAccess.LoadRentableRoomAsync(
                    context,
                    request.PropertyId,
                    request.RoomId,
                    token
                );
                if (room.IsFailure)
                {
                    return Result<Contract>.Failure(room.Error);
                }
                // The planned Occupants must fit the new Room.
                if (contract.Occupancies.Count > room.Value.Capacity)
                {
                    return Result<Contract>.Failure(
                        ContractErrors.CapacityExceeded(room.Value.Capacity)
                    );
                }
            }

            // Rent, agreed deposit and Room are locked once a deposit stands (BR-CONTRACT-012).
            if (await ContractMutationAccess.HasLiveDepositAsync(context, contract.Id, token))
            {
                var locked = new List<string>();
                if (request.RoomId != contract.RoomId)
                {
                    locked.Add(nameof(request.RoomId));
                }
                if (request.RentAmount != contract.Terms.RentAmount)
                {
                    locked.Add(nameof(request.RentAmount));
                }
                if (request.AgreedDepositAmount != contract.Terms.AgreedDepositAmount)
                {
                    locked.Add(nameof(request.AgreedDepositAmount));
                }
                if (locked.Count > 0)
                {
                    return Result<Contract>.Failure(ContractErrors.FieldsLocked(locked));
                }
            }

            var terms = ContractTerms.Create(
                request.RentAmount,
                request.BillingDay,
                request.ChargeStartBasis,
                request.AgreedDepositAmount,
                request.TextTerms,
                request.Note
            );
            var before = ContractTermsAuditSnapshot.Capture(contract);
            var after = new ContractTermsAuditSnapshot(
                request.RoomId,
                request.StartDate,
                request.PlannedEndDate,
                terms.RentAmount,
                terms.BillingDay,
                terms.ChargeStartBasis,
                terms.AgreedDepositAmount,
                terms.TextTerms,
                terms.Note
            );
            var changed = before.ChangedFieldsTo(after);
            if (changed.Count == 0)
            {
                // Nothing differs: keep the version and write no audit.
                return Result<Contract>.Success(contract);
            }
            contract.UpdateDraft(
                request.RoomId,
                request.StartDate,
                request.PlannedEndDate,
                terms,
                timeProvider.GetUtcNow()
            );
            context.SetOriginalContractVersion(contract, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    contract.Id,
                    request.PropertyId,
                    [ContractAuditDefinitions.ChangedFields.Change(null, string.Join(',', changed))]
                )
            );
            return Result<Contract>.Success(contract);
        }
    }
}
