using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class GetAccessUsersQueryHandler(IAccessStore store)
    : IRequestHandler<GetAccessUsersQuery, Result<PagedResult<AccessUserSummaryDto>>>,
        IRequestHandler<GetPropertyMembersQuery, Result<PagedResult<AccessUserSummaryDto>>>
{
    public Task<Result<PagedResult<AccessUserSummaryDto>>> Handle(
        GetAccessUsersQuery request,
        CancellationToken cancellationToken
    ) => ListAsync(null, request.Search, request.Page, request.PageSize, cancellationToken);

    public Task<Result<PagedResult<AccessUserSummaryDto>>> Handle(
        GetPropertyMembersQuery request,
        CancellationToken cancellationToken
    ) =>
        ListAsync(
            request.PropertyId,
            request.Search,
            request.Page,
            request.PageSize,
            cancellationToken
        );

    private async Task<Result<PagedResult<AccessUserSummaryDto>>> ListAsync(
        Guid? propertyId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken
    )
    {
        var pagination = new PageRequest(page, pageSize);
        var paging = await new PageRequestValidator<PageRequest>().ValidateAsync(
            pagination,
            cancellationToken
        );
        if (!paging.IsValid)
        {
            var errors = paging
                .Errors.GroupBy(failure =>
                    failure.PropertyName == nameof(PageRequest.PageSize)
                        ? AccessFields.PageSize
                        : AccessFields.Page
                )
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(failure => failure.ErrorMessage).ToArray()
                );
            return Result<PagedResult<AccessUserSummaryDto>>.Failure(
                ApplicationErrors.Validation(errors)
            );
        }
        if (search is { Length: > AccessLimits.SearchMaxLength })
        {
            return Result<PagedResult<AccessUserSummaryDto>>.Failure(
                ApplicationErrors.Validation(AccessFields.Search, AccessMessages.SearchTooLong)
            );
        }
        return await store.ListUsersAsync(propertyId, search, pagination, cancellationToken);
    }
}
