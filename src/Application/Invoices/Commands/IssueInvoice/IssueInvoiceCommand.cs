using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.IssueInvoice;

/// <summary>
/// Issues a draft: it takes the next code of the Property, today as its issue date, and the
/// amount the Contract still owes on earlier issued invoices. From then on it is not edited.
/// </summary>
[Audited(AuditAction.IssueInvoice)]
[Authorize(Capabilities.InvoiceManage, AuthorizationScope.Property)]
public sealed record IssueInvoiceCommand(Guid PropertyId, Guid InvoiceId, uint Version)
    : IRequest<Result<InvoiceChangedDto>>,
        IPropertyRequest,
        ITransactionalRequest;
