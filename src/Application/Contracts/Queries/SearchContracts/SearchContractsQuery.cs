using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Queries.SearchContracts;

/// <summary>
/// Contracts of the route Property. Searching by holder name needs contract.manage, because the
/// name is participant data a Cashier does not see (DEC-086). The name is never logged.
/// </summary>
[Authorize(Capabilities.ContractRead, AuthorizationScope.Property)]
public sealed record SearchContractsQuery(
    Guid PropertyId,
    string? Code = null,
    Guid? RoomId = null,
    string? Status = null,
    string? HolderName = null,
    DateOnly? StartFrom = null,
    DateOnly? StartTo = null
) : PagedQuery<ContractSummaryDto>, IConditionalPropertyCapabilities
{
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        string.IsNullOrWhiteSpace(HolderName) ? [] : [Capabilities.ContractManage];
}
