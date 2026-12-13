using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Reports.Search.Queries.Search;

/// <summary>
/// Searches the resources the caller may read, grouped by kind. Every role holds Property read,
/// so authorization only fixes the Properties in reach; each kind then narrows that scope to the
/// Properties where the caller holds its capability. The term is personal data: never logged,
/// traced or put in a URL.
/// </summary>
[Authorize(Capabilities.PropertyRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchQuery(
    string Term,
    IReadOnlyList<string>? Kinds = null,
    int? PageSize = null,
    string? DebtState = null
) : IRequest<Result<SearchResultDto>>;
