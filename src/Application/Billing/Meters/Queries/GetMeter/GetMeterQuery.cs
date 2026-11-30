using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Queries.GetMeter;

/// <summary>A Meter with its coverage, every reading and both ends of its replacement chain.</summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record GetMeterQuery(Guid PropertyId, Guid MeterId)
    : IRequest<Result<MeterDto>>,
        IPropertyRequest;
