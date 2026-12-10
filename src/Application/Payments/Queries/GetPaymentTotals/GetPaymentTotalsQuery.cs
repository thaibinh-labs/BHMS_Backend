using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Queries.GetPaymentTotals;

/// <summary>Count and totals, by method, of the payments the same filters as a search match.</summary>
[Authorize(Capabilities.PaymentRecord, AuthorizationScope.Property)]
public sealed record GetPaymentTotalsQuery(
    Guid PropertyId,
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null,
    string? Status = null
) : IRequest<Result<PaymentTotalsDto>>, IPropertyRequest, IPaymentFilter;
