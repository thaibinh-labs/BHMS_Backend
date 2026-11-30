using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Periods.Queries.ListBillingPeriods;

/// <summary>Periods of the route Property, newest first.</summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record ListBillingPeriodsQuery(Guid PropertyId)
    : PagedQuery<BillingPeriodDto>,
        IPropertyRequest;
