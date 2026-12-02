using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Readings.Queries.SearchMeterReadings;

/// <summary>Readings of the route Property's Meters, newest first, superseded ones included.</summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record SearchMeterReadingsQuery(
    Guid PropertyId,
    Guid? MeterId = null,
    Guid? BillingPeriodId = null,
    string? Context = null,
    string? Status = null
) : PagedQuery<MeterReadingRowDto>, IPropertyRequest;
