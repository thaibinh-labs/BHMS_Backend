using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Queries.GetPayment;

[Authorize(Capabilities.PaymentRecord, AuthorizationScope.Property)]
public sealed record GetPaymentQuery(Guid PropertyId, Guid PaymentId)
    : IRequest<Result<PaymentDto>>,
        IPropertyRequest;
