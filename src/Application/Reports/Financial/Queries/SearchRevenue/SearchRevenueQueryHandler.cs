using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchRevenue;

public sealed class SearchRevenueQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchRevenueQuery, Result<ReportPage<RevenueRowDto>>>
{
    private enum Kind
    {
        Collected = 0,
        Refunded = 1,
        Invoiced = 2,
        Unallocated = 3,
    }

    private sealed class Shown
    {
        public required Kind Kind { get; init; }
        public required Guid Id { get; init; }
        public required Guid PropertyId { get; init; }
        public required string PropertyCode { get; init; }
        public required Guid? PaymentId { get; init; }
        public required DateOnly Date { get; init; }
        public required string Code { get; init; }
        public required PaymentMethod? Method { get; init; }
        public required string? Reference { get; init; }
        public required string? Counterparty { get; init; }
        public required string? RoomCode { get; init; }
        public required long Amount { get; init; }
    }

    private sealed class Source
    {
        public required Kind Kind { get; init; }
        public required Guid Id { get; init; }
        public required Guid PropertyId { get; init; }
        public required string PropertyCode { get; init; }
        public required string PropertyOrder { get; init; }
        public required Guid? PaymentId { get; init; }
        public required DateOnly Date { get; init; }
        public required string Code { get; init; }
        public required PaymentMethod? Method { get; init; }
        public required string? Reference { get; init; }
        public required Guid? PayerContractId { get; init; }
        public required string? Counterparty { get; init; }
        public required string? RoomCode { get; init; }
        public required long Amount { get; init; }
    }

    public async Task<Result<ReportPage<RevenueRowDto>>> Handle(
        SearchRevenueQuery request,
        CancellationToken cancellationToken
    )
    {
        var kinds = request.Kind switch
        {
            RevenueKinds.Collected => new[] { Kind.Collected },
            RevenueKinds.Refunded => new[] { Kind.Refunded },
            RevenueKinds.Invoiced => new[] { Kind.Invoiced },
            RevenueKinds.Unallocated => new[] { Kind.Unallocated },
            _ => new[] { Kind.Collected, Kind.Refunded },
        };
        var period = ReportPeriod.Create(request.From, request.To);
        if (period.IsFailure && kinds is not [Kind.Unallocated])
        {
            return Result<ReportPage<RevenueRowDto>>.Failure(period.Error);
        }
        var method = request.Method is null
            ? (PaymentMethod?)null
            : PaymentValues.ParseMethod(request.Method);
        var canSeePayer = ReportVisibility.Holds(access.Scope, Capabilities.TenantRead);
        var canSeeRecipient = ReportVisibility.Holds(access.Scope, Capabilities.InvoiceRead);

        var page = await ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            scope =>
            {
                var branches = kinds.Select(kind =>
                    kind switch
                    {
                        Kind.Collected => Collected(scope, period.Value, method),
                        Kind.Refunded => Refunded(scope, period.Value, method),
                        Kind.Invoiced => Invoiced(scope, period.Value),
                        _ => Unallocated(scope, method),
                    }
                );
                return branches
                    .Aggregate((all, next) => all.Concat(next))
                    .OrderBy(row => row.PropertyOrder)
                    .ThenBy(row => row.PropertyId)
                    .ThenByDescending(row => row.Date)
                    .ThenBy(row => row.Kind)
                    .ThenBy(row => row.Code)
                    .ThenBy(row => row.Id);
            },
            // The payer is looked up for the rows of the page only, after the sort and the limit.
            row => new Shown
            {
                Kind = row.Kind,
                Id = row.Id,
                PaymentId = row.PaymentId,
                PropertyId = row.PropertyId,
                PropertyCode = row.PropertyCode,
                Date = row.Date,
                Code = row.Code,
                Method = row.Method,
                Reference = row.Reference,
                Counterparty =
                    row.PayerContractId == null
                        ? row.Counterparty
                        : (
                            from member in context.ContractMembers
                            where
                                member.ContractId == row.PayerContractId
                                && member.Role == ContractMemberRole.PrimaryContractHolder
                            join tenant in context.Tenants on member.TenantId equals tenant.Id
                            select tenant.FullName
                        ).FirstOrDefault(),
                RoomCode = row.RoomCode,
                Amount = row.Amount,
            },
            row => new RevenueRowDto(
                KindName(row.Kind),
                row.Id,
                row.PaymentId,
                row.PropertyId,
                row.PropertyCode,
                row.Date,
                row.Code,
                row.Method?.ToCanonicalValue(),
                row.Reference,
                (row.Kind == Kind.Invoiced ? canSeeRecipient : canSeePayer)(row.PropertyId)
                    ? row.Counterparty
                    : null,
                row.RoomCode,
                row.Amount
            ),
            cancellationToken
        );
        if (page.IsFailure || request.GeneratedAt is not { } since)
        {
            return page;
        }
        var scopeNow = ReportScope.Resolve(request.PropertyIds, access.Scope);
        var changed = false;
        foreach (var kind in kinds)
        {
            changed |= kind switch
            {
                Kind.Invoiced => await SourceChanges.InvoicesAsync(
                    context,
                    scopeNow,
                    since,
                    includeAllocations: false,
                    cancellationToken
                ),
                _ => await SourceChanges.PaymentsAsync(context, scopeNow, since, cancellationToken),
            };
        }
        return Result<ReportPage<RevenueRowDto>>.Success(page.Value with { OutOfDate = changed });
    }

    private static string KindName(Kind kind) =>
        kind switch
        {
            Kind.Collected => RevenueKinds.Collected,
            Kind.Refunded => RevenueKinds.Refunded,
            Kind.Invoiced => RevenueKinds.Invoiced,
            _ => RevenueKinds.Unallocated,
        };

    private IQueryable<Source> Collected(
        ReportScope scope,
        ReportPeriod period,
        PaymentMethod? method
    )
    {
        var payments = scope
            .Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId)
            .Where(payment =>
                payment.VoidedAt == null
                && payment.PaymentDate >= period.From
                && payment.PaymentDate <= period.To
            );
        if (method is { } only)
        {
            payments = payments.Where(payment => payment.Method == only);
        }
        return from payment in payments
            join property in context.Properties.AsNoTracking()
                on payment.PropertyId equals property.Id
            select new Source
            {
                Kind = Kind.Collected,
                Id = payment.Id,
                PaymentId = payment.Id,
                PropertyId = payment.PropertyId,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                Date = payment.PaymentDate,
                Code = payment.Code,
                Method = payment.Method,
                Reference = payment.Reference,
                PayerContractId = payment.ContractId,
                Counterparty = null,
                RoomCode = null,
                Amount = payment.Amount,
            };
    }

    private IQueryable<Source> Refunded(
        ReportScope scope,
        ReportPeriod period,
        PaymentMethod? method
    )
    {
        var payments = scope.Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId);
        var refunds = context
            .PaymentRefunds.AsNoTracking()
            .Where(refund => refund.RefundDate >= period.From && refund.RefundDate <= period.To);
        if (method is { } only)
        {
            refunds = refunds.Where(refund => refund.Method == only);
        }
        return from refund in refunds
            join payment in payments on refund.PaymentId equals payment.Id
            join property in context.Properties.AsNoTracking()
                on payment.PropertyId equals property.Id
            select new Source
            {
                Kind = Kind.Refunded,
                Id = refund.Id,
                PaymentId = payment.Id,
                PropertyId = payment.PropertyId,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                Date = refund.RefundDate,
                Code = payment.Code,
                Method = refund.Method,
                Reference = refund.Reference,
                PayerContractId = payment.ContractId,
                Counterparty = null,
                RoomCode = null,
                Amount = refund.Amount,
            };
    }

    private IQueryable<Source> Invoiced(ReportScope scope, ReportPeriod period) =>
        from invoice in scope
            .Apply(context.Invoices.AsNoTracking(), invoice => invoice.PropertyId)
            .Where(invoice =>
                invoice.Status == InvoiceStatus.Issued
                && invoice.IssueDate >= period.From
                && invoice.IssueDate <= period.To
            )
        join property in context.Properties.AsNoTracking() on invoice.PropertyId equals property.Id
        select new Source
        {
            Kind = Kind.Invoiced,
            Id = invoice.Id,
            PaymentId = null,
            PropertyId = invoice.PropertyId,
            PropertyCode = property.Code.Value,
            PropertyOrder = property.Code.NormalizedValue,
            Date = invoice.IssueDate!.Value,
            Code = invoice.Code!,
            Method = null,
            Reference = null,
            PayerContractId = null,
            Counterparty = invoice.RecipientName,
            RoomCode = invoice.RoomCode,
            Amount = (invoice.OriginalTotal ?? 0) + invoice.AdjustmentTotal,
        };

    // Allocations and refunds are grouped once per Payment and joined, not summed per row.
    private IQueryable<Source> Unallocated(ReportScope scope, PaymentMethod? method)
    {
        var payments = scope
            .Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId)
            .Where(payment => payment.VoidedAt == null);
        if (method is { } only)
        {
            payments = payments.Where(payment => payment.Method == only);
        }
        return (
            from balance in PaymentBalances.Of(context, scope, payments)
            join property in context.Properties.AsNoTracking()
                on balance.Payment.PropertyId equals property.Id
            select new Source
            {
                Kind = Kind.Unallocated,
                Id = balance.Payment.Id,
                PaymentId = balance.Payment.Id,
                PropertyId = balance.Payment.PropertyId,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                Date = balance.Payment.PaymentDate,
                Code = balance.Payment.Code,
                Method = balance.Payment.Method,
                Reference = balance.Payment.Reference,
                PayerContractId = balance.Payment.ContractId,
                Counterparty = null,
                RoomCode = null,
                Amount = balance.Net,
            }
        ).Where(row => row.Amount > 0);
    }
}
