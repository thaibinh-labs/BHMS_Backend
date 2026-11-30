using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Queries.SearchMeters;

/// <summary>Meters of the route Property with their coverage and latest official reading.</summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record SearchMetersQuery(
    Guid PropertyId,
    string? Code = null,
    string? Serial = null,
    Guid? RoomId = null,
    string? Utility = null,
    string? Status = null
) : PagedQuery<MeterSummaryDto>, IPropertyRequest;
