using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Reports.Search.Queries.Search;

public sealed class SearchQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchQuery, Result<SearchResultDto>>
{
    public async Task<Result<SearchResultDto>> Handle(
        SearchQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<SearchResultDto>.Failure(ApplicationErrors.Forbidden());
        }
        var requested = SearchKinds
            .All.Where(kind => request.Kinds?.Contains(kind) ?? true)
            .ToList();
        var scopes = requested.ToDictionary(
            kind => kind,
            kind => ScopeFor(SearchKinds.CapabilityOf(kind))
        );
        var denied = requested.Where(kind => scopes[kind].IsEmpty).ToList();
        if (denied.Count == requested.Count)
        {
            return Result<SearchResultDto>.Failure(ApplicationErrors.Forbidden());
        }

        var term = SearchTerm.Parse(request.Term);
        var size = request.PageSize ?? SearchLimits.DefaultPageSize;
        var sensitive = ScopeFor(Capabilities.TenantSensitiveRead);
        var groups = new List<SearchGroupDto>();
        await using var read = await ReportReadScope.BeginAsync(
            context,
            timeProvider,
            cancellationToken
        );
        var today = BusinessCalendar.Today(read.GeneratedAt);
        foreach (var kind in requested.Where(kind => !scopes[kind].IsEmpty))
        {
            var scope = scopes[kind];
            groups.Add(
                kind switch
                {
                    SearchKinds.Room => await SearchSources.RoomsAsync(
                        context,
                        scope,
                        term,
                        size,
                        cancellationToken
                    ),
                    SearchKinds.Tenant => await SearchSources.TenantsAsync(
                        context,
                        scope,
                        sensitive,
                        term,
                        size,
                        cancellationToken
                    ),
                    SearchKinds.Contract => await SearchSources.ContractsAsync(
                        context,
                        scope,
                        term,
                        size,
                        cancellationToken
                    ),
                    SearchKinds.Invoice => await SearchSources.InvoicesAsync(
                        context,
                        scope,
                        term,
                        size,
                        cancellationToken
                    ),
                    _ => await SearchSources.DebtAsync(
                        context,
                        scope,
                        term,
                        request.DebtState,
                        today,
                        size,
                        cancellationToken
                    ),
                }
            );
        }
        return Result<SearchResultDto>.Success(
            new(read.GeneratedAt, groups, denied, !sensitive.IsEmpty)
        );
    }

    /// <summary>The Properties of the request's scope where the caller holds the capability.</summary>
    private ReportScope ScopeFor(string capability)
    {
        var scope = access.Scope;
        return ReportScope.Resolve(
            null,
            scope.HasGlobalAccess
                ? scope
                : new PropertyScope(
                    false,
                    scope
                        .PropertyIds.Where(id => scope.CapabilitiesAt(id).Contains(capability))
                        .ToHashSet()
                )
        );
    }
}
