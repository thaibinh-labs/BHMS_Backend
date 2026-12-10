using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Queries.SearchDebt;

/// <summary>Issued invoices that still owe money, oldest due date first.</summary>
[Authorize(Capabilities.InvoiceRead, AuthorizationScope.Property)]
public sealed record SearchDebtQuery(
    Guid PropertyId,
    Guid? ContractId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null
) : PagedQuery<DebtRowDto>, IPropertyRequest, IDebtFilter;
