using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Commands.VoidDeposit;

public sealed class VoidDepositCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<VoidDepositCommand, Result<DepositRecordedDto>>
{
    public async Task<Result<DepositRecordedDto>> Handle(
        VoidDepositCommand request,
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
        // Only before activation: a held deposit is never voided.
        if (loaded.Value.Status is not (ContractStatus.Draft or ContractStatus.PendingSignature))
        {
            return Result<DepositRecordedDto>.Failure(ContractErrors.Lifecycle());
        }
        var deposit = await context.ContractDeposits.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.DepositId && candidate.ContractId == loaded.Value.Id,
            cancellationToken
        );
        if (deposit is null)
        {
            return Result<DepositRecordedDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Deposit,
                    request.DepositId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }

        var outcome = deposit.Void(request.Reason, access.UserId, timeProvider.GetUtcNow());
        if (outcome != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<DepositRecordedDto>.Failure(ContractErrors.Lifecycle());
        }
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                loaded.Value.Id,
                request.PropertyId,
                [],
                businessReason: request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<DepositRecordedDto>.Success(mapper.Map<DepositRecordedDto>(deposit));
    }
}
