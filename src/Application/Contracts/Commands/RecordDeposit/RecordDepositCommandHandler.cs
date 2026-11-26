using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.RecordDeposit;

public sealed class RecordDepositCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<RecordDepositCommand, Result<DepositRecordedDto>>
{
    public async Task<Result<DepositRecordedDto>> Handle(
        RecordDepositCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await ContractMutationAccess.LoadAsync(
            context,
            request.PropertyId,
            request.ContractId,
            cancellationToken,
            withParticipants: false
        );
        if (loaded.IsFailure)
        {
            return Result<DepositRecordedDto>.Failure(loaded.Error);
        }
        var contract = loaded.Value;
        if (contract.Status is not (ContractStatus.Draft or ContractStatus.PendingSignature))
        {
            return Result<DepositRecordedDto>.Failure(ContractErrors.Lifecycle());
        }
        if (contract.Terms.AgreedDepositAmount is not > 0)
        {
            return Result<DepositRecordedDto>.Failure(ContractErrors.DepositNotRequired());
        }
        if (request.Amount != contract.Terms.AgreedDepositAmount)
        {
            return Result<DepositRecordedDto>.Failure(
                ContractErrors.DepositAmountMismatch(contract.Terms.AgreedDepositAmount.Value)
            );
        }
        if (
            await ContractMutationAccess.HasLiveDepositAsync(
                context,
                contract.Id,
                cancellationToken
            )
        )
        {
            return Result<DepositRecordedDto>.Failure(ContractErrors.DepositExists());
        }

        var now = timeProvider.GetUtcNow();
        var deposit = ContractDeposit.Record(
            contract.Id,
            request.Amount,
            request.CollectedOn,
            BusinessCalendar.Today(now),
            request.Method,
            request.Reference
        );
        context.ContractDeposits.Add(deposit);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                [ContractAuditDefinitions.DepositMethodField.Change(null, deposit.Method)]
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<DepositRecordedDto>.Success(mapper.Map<DepositRecordedDto>(deposit));
    }
}
