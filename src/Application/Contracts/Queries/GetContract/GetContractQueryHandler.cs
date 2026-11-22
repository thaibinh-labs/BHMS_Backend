using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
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
        var roomCode = await context
            .Rooms.AsNoTracking()
            .Where(room => room.Id == contract.RoomId)
            .Select(room => room.Code.Value)
            .SingleAsync(cancellationToken);
        var tenantIds = contract.Members.Select(member => member.TenantId).ToList();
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
                roomCode,
                contract.StartDate,
                contract.PlannedEndDate,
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
                    : null
            )
        );
    }

    /// <summary>P1 bills monthly only (section 4.2 of the specification).</summary>
    private const string BillingCycle = "monthly";
}
