using AutoMapper;
using BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;
using BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;
using BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

/// <summary>Read-only money reports across the Properties the caller can reach.</summary>
public sealed class FinancialReports : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/reports/financial";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(GetFinancialSummary, "/summary")
            .Produces<FinancialSummaryResponse>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
        groupBuilder
            .MapPost(GetRevenueSeries, "/revenue-series")
            .Produces<RevenueSeriesResponse>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
        groupBuilder
            .MapPost(GetDebtBreakdown, "/debt-breakdown")
            .Produces<DebtBreakdownResponse>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
    }

    [EndpointSummary("Get financial summary")]
    [EndpointDescription(
        "Collected revenue (gross, refunded, net), invoiced, outstanding and overdue Debt, held Deposits and unallocated Payments for the selected Properties, with the same figures per Property and revenue by payment method. from and to are required and inclusive; compare adds the previous period of equal length. Requires report.financial.read. propertyIds is optional and is intersected with the Properties the caller can read."
    )]
    public static async Task<IResult> GetFinancialSummary(
        [FromBody] FinancialSummaryRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetFinancialSummaryQuery(
                request.PropertyIds,
                request.From,
                request.To,
                request.Compare
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<FinancialSummaryResponse>(result.Value));
    }

    [EndpointSummary("Get revenue by month")]
    [EndpointDescription(
        "Gross, refunded and net revenue and the invoiced total for each of the last months calendar months (1 to 12, default 6), ending with the month of to (default today). Months without data are 0. Requires report.financial.read."
    )]
    public static async Task<IResult> GetRevenueSeries(
        [FromBody] RevenueSeriesRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetRevenueSeriesQuery(request.PropertyIds, request.Months, request.To),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RevenueSeriesResponse>(result.Value));
    }

    [EndpointSummary("Get Debt breakdown")]
    [EndpointDescription(
        "Overdue Debt split into 1 to 7, 8 to 30 and over 30 days past the due date, the outstanding not yet due, and the five Rooms that owe the most. Requires report.financial.read."
    )]
    public static async Task<IResult> GetDebtBreakdown(
        [FromBody] DebtBreakdownRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetDebtBreakdownQuery(request.PropertyIds),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<DebtBreakdownResponse>(result.Value));
    }
}
