using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.SubmitContract;

public sealed class SubmitContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<SubmitContractCommand, Result<ContractUpdatedDto>>
{
    public async Task<Result<ContractUpdatedDto>> Handle(
        SubmitContractCommand request,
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
        var missing = contract.Terms.MissingForSubmit();
        if (missing.Count > 0)
        {
            return Result<ContractUpdatedDto>.Failure(ContractErrors.SubmitIncomplete(missing));
        }
        // The Room and the holder may have changed since the draft was saved.
        var room = await ContractMutationAccess.LoadRentableRoomAsync(
            context,
            request.PropertyId,
            contract.RoomId,
            cancellationToken
        );
        if (room.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(room.Error);
        }
        var holder = await ContractMutationAccess.CheckHolderAsync(
            context,
            request.PropertyId,
            contract.PrimaryHolder!.TenantId,
            cancellationToken
        );
        if (holder.IsFailure)
        {
            return Result<ContractUpdatedDto>.Failure(holder.Error);
        }

        contract.Submit(timeProvider.GetUtcNow());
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
