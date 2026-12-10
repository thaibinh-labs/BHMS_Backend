using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Queries.SearchPayments;

[Authorize(Capabilities.PaymentRecord, AuthorizationScope.Property)]
public sealed record SearchPaymentsQuery(
    Guid PropertyId,
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null,
    string? Status = null
) : PagedQuery<PaymentSummaryRowDto>, IPropertyRequest, IPaymentFilter;
