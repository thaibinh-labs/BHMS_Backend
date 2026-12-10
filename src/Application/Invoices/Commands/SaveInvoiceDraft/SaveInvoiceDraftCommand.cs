using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Commands.SaveInvoiceDraft;

/// <summary>A charge or a discount typed in by the user; the amount is given positive.</summary>
public sealed record ManualInvoiceLineInput(
    string Kind,
    string Description,
    long Amount,
    string Reason
);

/// <summary>
/// Saves a draft: the due date, the note, and the complete list of manual lines, which
/// replaces the ones it had. Generated lines are not edited.
/// </summary>
[Audited(AuditAction.SaveInvoiceDraft)]
[Authorize(Capabilities.InvoiceManage, AuthorizationScope.Property)]
public sealed record SaveInvoiceDraftCommand(
    Guid PropertyId,
    Guid InvoiceId,
    DateOnly DueDate,
    string? Note,
    IReadOnlyList<ManualInvoiceLineInput> Lines,
    uint Version
) : IRequest<Result<InvoiceChangedDto>>, IPropertyRequest, ITransactionalRequest;
