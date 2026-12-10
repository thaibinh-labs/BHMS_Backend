using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.AdjustInvoice;

/// <summary>
/// Raises or lowers what an issued invoice charges, with a description and a reason. The
/// adjustment is kept; a wrong one is offset by another.
/// </summary>
[Audited(AuditAction.AdjustInvoice)]
[Authorize(Capabilities.InvoiceCorrect, AuthorizationScope.Property)]
public sealed record AdjustInvoiceCommand(
    Guid PropertyId,
    Guid InvoiceId,
    long Amount,
    string Description,
    string Reason,
    uint Version
) : IRequest<Result<InvoiceChangedDto>>, IPropertyRequest, ITransactionalRequest;
