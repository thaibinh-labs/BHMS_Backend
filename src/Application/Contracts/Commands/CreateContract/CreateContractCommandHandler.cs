using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.CreateContract;

public sealed class CreateContractCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IPropertySequences sequences,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<CreateContractCommand, Result<ContractCreatedDto>>
{
    public async Task<Result<ContractCreatedDto>> Handle(
        CreateContractCommand request,
        CancellationToken cancellationToken
    )
    {
        var property = await context
            .Properties.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == request.PropertyId,
                cancellationToken
            );
        if (property is null)
        {
            return Result<ContractCreatedDto>.Failure(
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
            cancellationToken
        );
        if (room.IsFailure)
        {
            return Result<ContractCreatedDto>.Failure(room.Error);
        }
        var holder = await ContractMutationAccess.CheckHolderAsync(
            context,
            request.PropertyId,
            request.PrimaryContractHolderTenantId,
            cancellationToken
        );
        if (holder.IsFailure)
        {
            return Result<ContractCreatedDto>.Failure(holder.Error);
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
            cancellationToken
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
                access.AuditActor,
                contract.Id,
                request.PropertyId,
                []
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractCreatedDto>.Success(mapper.Map<ContractCreatedDto>(contract));
    }
}
