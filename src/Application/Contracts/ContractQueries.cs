using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts;

/// <summary>Loads a Contract tracked, found only under the route Property.</summary>
internal static class ContractQueries
{
    /// <summary>Includes the members and stays that participant and lifecycle rules read.</summary>
    internal static IQueryable<Contract> WithParticipants(this IQueryable<Contract> contracts) =>
        contracts.Include(contract => contract.Members).Include(contract => contract.Occupancies);

    internal static async Task<Result<Contract>> FindInPropertyAsync(
        this IQueryable<Contract> contracts,
        Guid propertyId,
        Guid contractId,
        CancellationToken cancellationToken
    )
    {
        var contract = await contracts.SingleOrDefaultAsync(
            candidate => candidate.Id == contractId && candidate.PropertyId == propertyId,
            cancellationToken
        );
        return contract is null
            ? Result<Contract>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Contract,
                    contractId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Contract>.Success(contract);
    }
}
