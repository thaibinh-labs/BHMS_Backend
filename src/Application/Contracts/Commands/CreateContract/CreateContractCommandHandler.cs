using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.CreateContract;

public sealed class CreateContractCommandHandler(
    IApplicationDbContext context,
    IPropertySequences sequences,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<CreateContractCommand, Result<ContractCreatedDto>>
{
    public Task<Result<ContractCreatedDto>> Handle(
        CreateContractCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<ContractCreatedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Contract, Result<ContractCreatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            contract =>
                Result<ContractCreatedDto>.Success(
                    new ContractCreatedDto(
                        contract.Id,
                        contract.PropertyId,
                        contract.Code,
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
                null,
                Capabilities.ContractManage,
                token
            );
            if (access.IsFailure)
            {
                return Result<Contract>.Failure(access.Error);
            }
            var property = await context
                .Properties.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == request.PropertyId, token);
            if (property is null)
            {
                return Result<Contract>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Property,
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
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
            var holder = await ContractMutationAccess.CheckHolderAsync(
                context,
                request.PropertyId,
                request.PrimaryContractHolderTenantId,
                token
            );
            if (holder.IsFailure)
            {
                return Result<Contract>.Failure(holder.Error);
            }

            var terms = ContractTerms.Create(
                request.RentAmount ?? room.Value.CurrentRentalPrice.Amount,
                request.BillingDay,
                request.ChargeStartBasis,
                request.AgreedDepositAmount,
                request.TextTerms,
                request.Note
            );
            var sequence = await sequences.NextAsync(
                ContractSequences.Contract,
                request.PropertyId,
                token
            );
            var contract = Contract.Create(
                request.PropertyId,
                request.RoomId,
                property.Code.NormalizedValue,
                sequence,
                request.StartDate,
                request.PlannedEndDate,
                terms,
                request.PrimaryContractHolderTenantId,
                timeProvider.GetUtcNow()
            );
            context.Contracts.Add(contract);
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
