using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Queries.GetInvoice;

/// <summary>An invoice of the route Property with its lines and warnings.</summary>
[Authorize(Capabilities.InvoiceRead, AuthorizationScope.Property)]
public sealed record GetInvoiceQuery(Guid PropertyId, Guid InvoiceId)
    : IRequest<Result<InvoiceDto>>,
        IPropertyRequest;
