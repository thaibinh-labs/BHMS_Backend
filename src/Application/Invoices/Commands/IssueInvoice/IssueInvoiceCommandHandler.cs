using BHMS_Backend.Application.Billing.Assignments;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Invoices.Auditing;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Invoices.Commands.IssueInvoice;

public sealed class IssueInvoiceCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IPropertySequences sequences,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<IssueInvoiceCommand, Result<InvoiceChangedDto>>
{
    public async Task<Result<InvoiceChangedDto>> Handle(
        IssueInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Invoices.FindInPropertyAsync(
            request.PropertyId,
            request.InvoiceId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<InvoiceChangedDto>.Failure(loaded.Error);
        }
        var invoice = loaded.Value;
        if (invoice.Version != request.Version)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.Concurrency());
        }
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotDraft());
        }
        var now = timeProvider.GetUtcNow();
        var today = BusinessCalendar.Today(now);
        if (!invoice.HasIssuableTotal)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.TotalNotPositive());
        }
        if (!invoice.IsDueOnOrAfter(today))
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.DueDateInvalid());
        }
        if (!await PricesUnchangedAsync(invoice, cancellationToken))
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.PricesChanged());
        }
        var propertyCode = await context
            .Properties.Where(property => property.Id == request.PropertyId)
            .Select(property => property.Code.Value)
            .SingleAsync(cancellationToken);
        var sequence = await sequences.NextAsync(
            InvoiceSequences.Invoice,
            request.PropertyId,
            cancellationToken
        );
        var prior = await InvoiceBalances.OutstandingOfAsync(
            context,
            invoice.ContractId,
            invoice.Id,
            cancellationToken
        );
        if (
            invoice.Issue(propertyCode, sequence, today, prior, access.UserId, now)
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotDraft());
        }
        context.SetOriginalVersion(invoice, request.Version);
        audit.Resource(invoice.Id, invoice.Code);
        audit.Change([
            InvoiceAuditDefinitions.Code.Change(null, invoice.Code),
            InvoiceAuditDefinitions.Total.Change(null, invoice.Total.ToString()),
        ]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceChangedDto>.Success(new(invoice.Id, invoice.Version));
    }

    /// <summary>A prepaid line keeps the price it was drafted with; issue checks it still applies.</summary>
    private async Task<bool> PricesUnchangedAsync(
        Invoice invoice,
        CancellationToken cancellationToken
    )
    {
        var prepaid = invoice
            .Lines.Where(line => line.Kind == InvoiceLineKind.PrepaidService)
            .ToList();
        if (prepaid.Count == 0)
        {
            return true;
        }
        var serviceIds = prepaid.Select(line => line.ServiceId!.Value).Distinct().ToArray();
        var services = await context
            .Services.AsNoTracking()
            .Where(service => serviceIds.Contains(service.Id))
            .ToListAsync(cancellationToken);
        var series = await context
            .PolicySeries.AsNoTracking()
            .Where(candidate => serviceIds.Contains(candidate.ServiceId))
            .ToListAsync(cancellationToken);
        var versions = await context
            .PolicyVersions.AsNoTracking()
            .Where(candidate =>
                candidate.PropertyId == invoice.PropertyId
                && candidate.Status == PolicyVersionStatus.Active
            )
            .ToListAsync(cancellationToken);
        var assignments = await context
            .ContractServiceAssignments.AsNoTracking()
            .Where(assignment => assignment.ContractId == invoice.ContractId)
            .ToListAsync(cancellationToken);
        return prepaid.All(line =>
        {
            var service = services.Single(candidate => candidate.Id == line.ServiceId);
            var (_, _, version) = PolicyResolver.Pick(
                service,
                series,
                versions,
                assignments,
                line.Month
            );
            return version?.Id == line.PolicyVersionId;
        });
    }
}
