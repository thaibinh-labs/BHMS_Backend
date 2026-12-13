using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchRevenue;

/// <summary>
/// The records behind a revenue figure: collected Payments and refunds by default, or only one
/// <c>Kind</c>: collected, refunded, invoiced, or unallocated Payments. The period applies to all
/// kinds but unallocated, which is a current snapshot.
/// </summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchRevenueQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    string? Kind = null,
    string? Method = null,
    DateTimeOffset? GeneratedAt = null
) : ReportPagedQuery<RevenueRowDto>;
