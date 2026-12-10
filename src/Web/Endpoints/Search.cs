using AutoMapper;
using BHMS_Backend.Application.Reports.Search.Queries.Search;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

/// <summary>Search across the resources the caller may read.</summary>
public sealed class Search : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/search";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // The term and the matches carry personal data, so no cache may keep them.
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(SearchResources, "/")
            .Produces<SearchResponse>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.SensitiveSearch);
    }

    [EndpointSummary("Search Rooms, Tenants, Contracts, Invoices and Debt")]
    [EndpointDescription(
        "Matches term against the codes of Rooms, Contracts and Invoices (exact or partial, case-insensitive), the name and phone of Tenants (accent- and case-insensitive; the document number only with tenant.sensitive.read, exact) and open Debt by invoice, Contract or Room code or recipient name. Results are grouped by kind; kinds is optional and defaults to all. pageSize (1 to 25, default 10) applies to each group, and totalCount is the number of matches in scope. debtState narrows the debt group to overdue, unpaid or partially_paid. Scope is applied first: a resource outside the caller's Properties is absent, exactly like one that does not exist. Phones are masked except for the current primary Contract holder or a reader with tenant.sensitive.read. The term travels in the body only."
    )]
    public static async Task<IResult> SearchResources(
        [FromBody] SearchRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchQuery(request.Term, request.Kinds, request.PageSize, request.DebtState),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<SearchResponse>(result.Value));
    }
}
