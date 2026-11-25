using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Queries.ListDeposits;

/// <summary>
/// Deposits of the route Property, for reconciliation. Voided records are included and marked.
/// A Cashier holds <c>contract.read</c>, so the list needs nothing more.
/// </summary>
[Authorize(Capabilities.ContractRead, AuthorizationScope.Property)]
public sealed record ListDepositsQuery(
    Guid PropertyId,
    Guid? ContractId = null,
    Guid? RoomId = null,
    string? Status = null,
    string? Method = null,
    DateOnly? CollectedFrom = null,
    DateOnly? CollectedTo = null
) : PagedQuery<DepositSummaryDto>, IPropertyRequest;
