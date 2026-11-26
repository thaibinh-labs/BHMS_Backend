using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.UpdateContract;

public sealed class UpdateContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<UpdateContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        UpdateContractCommand request,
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
        if (request.RoomId != contract.RoomId)
        {
            var room = await ContractMutationAccess.LoadRentableRoomAsync(
                context,
                request.PropertyId,
                request.RoomId,
                cancellationToken
            );
            if (room.IsFailure)
            {
                return Result<ContractUpdatedDto>.Failure(room.Error);
            }
            if (contract.Occupancies.Count > room.Value.Capacity)
            {
                return Result<ContractUpdatedDto>.Failure(
                    ContractErrors.CapacityExceeded(room.Value.Capacity)
                );
            }
        }

        // Rent, agreed deposit and Room are locked once a deposit stands.
        if (
            await ContractMutationAccess.HasLiveDepositAsync(
                context,
                contract.Id,
                cancellationToken
            )
        )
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
                return Result<ContractUpdatedDto>.Failure(ContractErrors.FieldsLocked(locked));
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
            // Saved here so the response carries the new version.
            await context.SaveChangesAsync(cancellationToken);
            return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
        }
        contract.UpdateDraft(
            request.RoomId,
            request.StartDate,
            request.PlannedEndDate,
            terms,
            timeProvider.GetUtcNow()
        );
        context.SetOriginalVersion(contract, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                [ContractAuditDefinitions.ChangedFields.Change(null, string.Join(',', changed))]
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractUpdatedDto>.Success(mapper.Map<ContractUpdatedDto>(contract));
    }
}
