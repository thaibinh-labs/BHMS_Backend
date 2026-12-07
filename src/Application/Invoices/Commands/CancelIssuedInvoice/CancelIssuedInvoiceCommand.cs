using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.CancelIssuedInvoice;

/// <summary>
/// Cancels an issued invoice that has no payment allocated and no adjustment, and frees its
/// sources for another invoice.
/// </summary>
[Audited(AuditAction.CancelIssuedInvoice)]
[Authorize(Capabilities.InvoiceCorrect, AuthorizationScope.Property)]
public sealed record CancelIssuedInvoiceCommand(
    Guid PropertyId,
    Guid InvoiceId,
    string Reason,
    uint Version
) : IRequest<Result<InvoiceChangedDto>>, IPropertyRequest, ITransactionalRequest;
