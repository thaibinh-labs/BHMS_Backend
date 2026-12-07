using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.CreateSettlementInvoice;

/// <summary>
/// Makes the settlement invoice draft of an ended Contract: what is owed up to the end date and
/// not yet invoiced. Leftover drafts of the Contract are cancelled, and prepaid days after the
/// end date are taken off the issued invoices.
/// </summary>
[Audited(AuditAction.CreateSettlementInvoice)]
[Authorize(Capabilities.InvoiceManage, AuthorizationScope.Property)]
public sealed record CreateSettlementInvoiceCommand(Guid PropertyId, Guid ContractId)
    : IRequest<Result<InvoiceSettlementDto>>,
        IPropertyRequest,
        ITransactionalRequest;
