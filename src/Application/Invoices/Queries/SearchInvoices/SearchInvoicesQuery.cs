using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Queries.SearchInvoices;

/// <summary>Invoices of the route Property; every filter narrows the result.</summary>
[Authorize(Capabilities.InvoiceRead, AuthorizationScope.Property)]
public sealed record SearchInvoicesQuery(
    Guid PropertyId,
    string? Code = null,
    string? RoomCode = null,
    Guid? ContractId = null,
    string? Recipient = null,
    string? Month = null,
    string? Status = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null
) : PagedQuery<InvoiceSummaryDto>, IPropertyRequest;
