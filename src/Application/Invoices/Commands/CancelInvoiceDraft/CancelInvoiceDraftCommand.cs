using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.CancelInvoiceDraft;

/// <summary>Cancels a draft with a reason and frees its sources for another draft.</summary>
[Audited(AuditAction.CancelInvoiceDraft)]
[Authorize(Capabilities.InvoiceManage, AuthorizationScope.Property)]
public sealed record CancelInvoiceDraftCommand(
    Guid PropertyId,
    Guid InvoiceId,
    string Reason,
    uint Version
) : IRequest<Result<InvoiceChangedDto>>, IPropertyRequest, ITransactionalRequest;
