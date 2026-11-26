using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: every account, for access administration.</summary>
[Authorize(Capabilities.AccessUsersManage)]
public sealed record GetAccessUsersQuery(string? Search, int Page, int PageSize)
    : IRequest<Result<PagedResult<AccessUserSummaryDto>>>;

/// <summary>The active members of one Property.</summary>
[Authorize(Capabilities.AccessUsersManage, AuthorizationScope.Property)]
public sealed record GetPropertyMembersQuery(
    Guid PropertyId,
    string? Search,
    int Page,
    int PageSize
) : IRequest<Result<PagedResult<AccessUserSummaryDto>>>, IPropertyRequest;
