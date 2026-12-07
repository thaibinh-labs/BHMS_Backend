using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.GenerateInvoiceDrafts;

/// <summary>
/// Creates the base invoice draft of a calendar month (<c>YYYY-MM</c>) for each listed active
/// Contract. A Contract that cannot be invoiced is reported in the result and does not stop the
/// others.
/// </summary>
[Audited(AuditAction.GenerateInvoiceDrafts)]
[Authorize(Capabilities.InvoiceManage, AuthorizationScope.Property)]
public sealed record GenerateInvoiceDraftsCommand(
    Guid PropertyId,
    string Month,
    IReadOnlyList<Guid> ContractIds
) : IRequest<Result<InvoiceDraftsDto>>, IPropertyRequest, ITransactionalRequest;
