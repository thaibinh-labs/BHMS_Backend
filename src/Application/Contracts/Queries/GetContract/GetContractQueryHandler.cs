using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts.Queries.GetContract;

public sealed class GetContractQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService
) : IRequestHandler<GetContractQuery, Result<ContractDto>>
{
    public async Task<Result<ContractDto>> Handle(
        GetContractQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<ContractDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        var access = await accessService.GetPropertyAccessAsync(
            userId,
            request.PropertyId,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return Result<ContractDto>.Failure(access.Error);
        }
        // The Property comes from the stored Contract, never from the client alone.
        var contract = await context
            .Contracts.AsNoTracking()
            .Include(candidate => candidate.Members)
            .Include(candidate => candidate.Occupancies)
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.ContractId
                    && candidate.PropertyId == request.PropertyId,
                cancellationToken
            );
        if (contract is null)
        {
            return Result<ContractDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Contract, request.ContractId)
            );
        }
        var room = await context
            .Rooms.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == contract.RoomId, cancellationToken);
        var tenantIds = contract
            .Members.Select(member => member.TenantId)
            .Concat(contract.Occupancies.Select(occupancy => occupancy.TenantId))
            .Distinct()
            .ToList();
        var tenants = await context
            .Tenants.AsNoTracking()
            .Where(tenant => tenantIds.Contains(tenant.Id))
            .Select(tenant => new
            {
                tenant.Id,
                tenant.FullName,
                tenant.Phone,
                tenant.Email,
            })
            .ToDictionaryAsync(tenant => tenant.Id, cancellationToken);
        var deposits = await context
            .ContractDeposits.AsNoTracking()
            .Where(deposit => deposit.ContractId == contract.Id)
            .OrderBy(deposit => deposit.Created)
            .ThenBy(deposit => deposit.Id)
            .ToListAsync(cancellationToken);
        var attachments = await context
            .ContractAttachments.AsNoTracking()
            .Where(attachment => attachment.ContractId == contract.Id)
            .OrderBy(attachment => attachment.UploadedAt)
            .ThenBy(attachment => attachment.Id)
            .ToListAsync(cancellationToken);
        // What stops a pending Contract from activating, from the same rules activation uses.
        var blockers =
            contract.Status == ContractStatus.PendingSignature
                ? (
                    await ContractActivationCheck.EvaluateAsync(
                        context,
                        contract,
                        room,
                        deposits.FirstOrDefault(deposit => deposit.Status != DepositStatus.Voided),
                        null,
                        cancellationToken
                    )
                )
                    .Select(blocker => blocker.Code)
                    .ToList()
                : [];
        var canReadParticipants = access.Value.EffectiveCapabilities.Contains(
            Capabilities.ContractManage
        );
        var holder = contract.PrimaryHolder is { } primary ? tenants[primary.TenantId] : null;
        var terms = contract.Terms;
        return Result<ContractDto>.Success(
            new ContractDto(
                contract.Id,
                contract.PropertyId,
                contract.Code,
                contract.Status.ToCanonicalValue(),
                contract.Version,
                contract.Created,
                contract.RoomId,
                room.Code.Value,
                contract.StartDate,
                contract.PlannedEndDate,
                room.Status.ToCanonicalValue(),
                room.Capacity,
                contract.Occupancies.Count(occupancy =>
                    occupancy.Status != OccupancyStatus.Cancelled
                ),
                contract.SignedOn,
                contract.SignedAt,
                contract
                    .Occupancies.Where(stay =>
                        stay.Status is OccupancyStatus.Active or OccupancyStatus.Ended
                    )
                    .Select(stay => (DateOnly?)stay.StartDate)
                    .Min(),
                contract.ActualEndDate,
                contract.ClosureReason,
                contract.ClosedAt,
                contract.CancelReason,
                contract.CancelledAt,
                blockers,
                new ContractTermsDto(
                    terms.RentAmount,
                    CurrencyCodes.Vnd,
                    BillingCycle,
                    terms.BillingDay,
                    terms.ChargeStartBasis,
                    terms.AgreedDepositAmount,
                    terms.TextTerms,
                    terms.Note
                ),
                deposits.Any(deposit => deposit.Status != DepositStatus.Voided),
                deposits
                    .Select(deposit => new ContractDepositDto(
                        deposit.Id,
                        deposit.Amount,
                        deposit.CollectedOn,
                        deposit.Method,
                        deposit.Reference,
                        deposit.Status.ToCanonicalValue(),
                        deposit.VoidReason,
                        deposit.VoidedAt,
                        deposit.Created
                    ))
                    .ToList(),
                attachments
                    .Select(attachment => new ContractAttachmentDto(
                        attachment.Id,
                        attachment.ContentType,
                        attachment.Size,
                        attachment.UploadedAt
                    ))
                    .ToList(),
                terms.MissingForSubmit(),
                canReadParticipants,
                holder?.Phone,
                canReadParticipants
                    ? contract
                        .Members.OrderByDescending(member => member.IsPrimary)
                        .ThenBy(member => tenants[member.TenantId].FullName)
                        .Select(member => new ContractMemberDto(
                            member.TenantId,
                            tenants[member.TenantId].FullName,
                            tenants[member.TenantId].Phone,
                            tenants[member.TenantId].Email,
                            member.Role,
                            member.IsPrimary
                        ))
                        .ToList()
                    : null,
                canReadParticipants
                    ? contract
                        .Occupancies.OrderBy(occupancy => tenants[occupancy.TenantId].FullName)
                        .Select(occupancy => new ContractOccupantDto(
                            occupancy.TenantId,
                            tenants[occupancy.TenantId].FullName,
                            occupancy.Status.ToCanonicalValue(),
                            occupancy.StartDate,
                            occupancy.EndDate
                        ))
                        .ToList()
                    : null
            )
        );
    }

    /// <summary>P1 bills monthly only (section 4.2 of the specification).</summary>
    private const string BillingCycle = "monthly";
}
