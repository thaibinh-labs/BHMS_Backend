using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.RecordDeposit;

public sealed class RecordDepositCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<RecordDepositCommand, Result<DepositRecordedDto>>
{
    public Task<Result<DepositRecordedDto>> Handle(
        RecordDepositCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<DepositRecordedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<ContractDeposit, Result<DepositRecordedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            deposit =>
                Result<DepositRecordedDto>.Success(
                    new DepositRecordedDto(
                        deposit.Id,
                        deposit.ContractId,
                        deposit.Status.ToCanonicalValue()
                    )
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
            // A second live deposit races the first; the unique index decides.
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    ContractConstraintNames.DepositOnePerContract
                )
                    ? ContractErrors.DepositExists()
                    : null,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<ContractDeposit>> MutateAsync(
            MutationAttempt attempt,
            CancellationToken token
        )
        {
            var access = await ContractMutationAccess.AuthorizeAsync(
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.ContractId,
                Capabilities.DepositRecord,
                token
            );
            if (access.IsFailure)
            {
                return Result<ContractDeposit>.Failure(access.Error);
            }
            var loaded = await ContractMutationAccess.LoadAsync(
                context,
                request.PropertyId,
                request.ContractId,
                token,
                withParticipants: false
            );
            if (loaded.IsFailure)
            {
                return Result<ContractDeposit>.Failure(loaded.Error);
            }
            var contract = loaded.Value;
            if (contract.Status is not (ContractStatus.Draft or ContractStatus.PendingSignature))
            {
                return Result<ContractDeposit>.Failure(ContractErrors.Lifecycle());
            }
            if (contract.Terms.AgreedDepositAmount is not > 0)
            {
                return Result<ContractDeposit>.Failure(ContractErrors.DepositNotRequired());
            }
            if (request.Amount != contract.Terms.AgreedDepositAmount)
            {
                return Result<ContractDeposit>.Failure(
                    ContractErrors.DepositAmountMismatch(contract.Terms.AgreedDepositAmount.Value)
                );
            }
            if (await ContractMutationAccess.HasLiveDepositAsync(context, contract.Id, token))
            {
                return Result<ContractDeposit>.Failure(ContractErrors.DepositExists());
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
                    attempt.AuditContext!.Actor,
                    contract.Id,
                    request.PropertyId,
                    [ContractAuditDefinitions.DepositMethodField.Change(null, deposit.Method)]
                )
            );
            return Result<ContractDeposit>.Success(deposit);
        }
    }
}
