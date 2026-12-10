using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;

public sealed class GetFinancialSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<GetFinancialSummaryQuery, Result<FinancialSummaryDto>>
{
    private sealed record PropertyRow(Guid Id, string Code, string Name);

    private sealed record FactRow(Guid PropertyId, FactKind Kind, int Prior, long Sum);

    private sealed record HeldRow(Guid PropertyId, int Count, long Total);

    private sealed record Loaded(
        DateTimeOffset GeneratedAt,
        List<PropertyRow> Properties,
        List<FactRow> Facts,
        List<DebtPropertyTotals> Debt,
        List<HeldRow> Deposits,
        List<HeldRow> Unallocated
    );

    private sealed class Open
    {
        public required Guid PropertyId { get; init; }
        public required long Net { get; init; }
    }

    public async Task<Result<FinancialSummaryDto>> Handle(
        GetFinancialSummaryQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<FinancialSummaryDto>.Failure(ApplicationErrors.Forbidden());
        }
        var period = ReportPeriod.Create(request.From, request.To);
        if (period.IsFailure)
        {
            return Result<FinancialSummaryDto>.Failure(period.Error);
        }
        var current = period.Value;
        var scope = ReportScope.Resolve(request.PropertyIds, access.Scope);
        var loaded = scope.IsEmpty
            ? new Loaded(timeProvider.GetUtcNow(), [], [], [], [], [])
            : await LoadAsync(scope, current, request.Compare, cancellationToken);

        var rows = loaded
            .Properties.Select(property =>
                (property, figures: FiguresOf(loaded, property.Id, previous: false))
            )
            .ToList();
        var totals = FinancialSum.Of(rows.Select(row => row.figures));
        var previous = request.Compare ? current.Previous : null;
        return Result<FinancialSummaryDto>.Success(
            new(
                loaded.GeneratedAt,
                [.. loaded.Properties.Select(property => property.Id)],
                new(current.From, current.To),
                previous is null ? null : new(previous.From, previous.To),
                totals,
                previous is null ? null : ComparisonOf(loaded, totals),
                [
                    .. rows.Select(row => new FinancialPropertyDto(
                        row.property.Id,
                        row.property.Code,
                        row.property.Name,
                        row.figures
                    )),
                ],
                [
                    .. Enum.GetValues<PaymentMethod>()
                        .Select(method => new RevenueMethodDto(
                            method.ToCanonicalValue(),
                            RevenueOf(loaded, null, method, previous: false)
                        )),
                ]
            )
        );
    }

    private async Task<Loaded> LoadAsync(
        ReportScope scope,
        ReportPeriod period,
        bool compare,
        CancellationToken cancellationToken
    )
    {
        await using var read = await ReportReadScope.BeginAsync(
            context,
            timeProvider,
            cancellationToken
        );
        var today = BusinessCalendar.Today(read.GeneratedAt);
        var from = period.From;
        var lower = compare ? period.Previous.From : from;

        var properties = await scope
            .Apply(context.Properties.AsNoTracking(), property => property.Id)
            .OrderBy(property => property.Code.NormalizedValue)
            .ThenBy(property => property.Id)
            .Select(property => new PropertyRow(property.Id, property.Code.Value, property.Name))
            .ToListAsync(cancellationToken);
        var facts = await FinancialFacts
            .Between(context, scope, lower, period.To)
            .GroupBy(fact => new
            {
                fact.PropertyId,
                fact.Kind,
                Prior = fact.Date < from ? 1 : 0,
            })
            .Select(group => new FactRow(
                group.Key.PropertyId,
                group.Key.Kind,
                group.Key.Prior,
                group.Sum(fact => fact.Amount)
            ))
            .ToListAsync(cancellationToken);
        var debt = await DebtTotals.ByPropertyAsync(
            DebtFilter.Open(context, scope, NoDebtCriteria.Instance, today),
            today,
            cancellationToken
        );
        var deposits = await (
            from deposit in context.ContractDeposits.AsNoTracking()
            where deposit.Status == DepositStatus.Held
            join contract in scope.Apply(
                context.Contracts.AsNoTracking(),
                contract => contract.PropertyId
            )
                on deposit.ContractId equals contract.Id
            group deposit by contract.PropertyId into byProperty
            select new HeldRow(
                byProperty.Key,
                byProperty.Count(),
                byProperty.Sum(deposit => deposit.Amount)
            )
        ).ToListAsync(cancellationToken);
        var unallocated = await UnallocatedAsync(scope, cancellationToken);
        return new(read.GeneratedAt, properties, facts, debt, deposits, unallocated);
    }

    // Allocations and refunds are grouped once per Payment and joined, not summed per row.
    private async Task<List<HeldRow>> UnallocatedAsync(
        ReportScope scope,
        CancellationToken cancellationToken
    )
    {
        var payments = scope
            .Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId)
            .Where(payment => payment.VoidedAt == null);
        var allocated = context
            .PaymentAllocations.Where(allocation =>
                payments.Select(payment => payment.Id).Contains(allocation.PaymentId)
            )
            .GroupBy(allocation => allocation.PaymentId)
            .Select(group => new { PaymentId = group.Key, Sum = group.Sum(item => item.Amount) });
        var refunded = context
            .PaymentRefunds.Where(refund =>
                payments.Select(payment => payment.Id).Contains(refund.PaymentId)
            )
            .GroupBy(refund => refund.PaymentId)
            .Select(group => new { PaymentId = group.Key, Sum = group.Sum(item => item.Amount) });
        return await (
            from payment in payments
            join allocation in allocated on payment.Id equals allocation.PaymentId into allocations
            from allocation in allocations.DefaultIfEmpty()
            join refund in refunded on payment.Id equals refund.PaymentId into refunds
            from refund in refunds.DefaultIfEmpty()
            select new Open
            {
                PropertyId = payment.PropertyId,
                Net = payment.Amount - ((long?)allocation.Sum ?? 0) - ((long?)refund.Sum ?? 0),
            }
        )
            .Where(open => open.Net > 0)
            .GroupBy(open => open.PropertyId)
            .Select(group => new HeldRow(group.Key, group.Count(), group.Sum(open => open.Net)))
            .ToListAsync(cancellationToken);
    }

    private static long Sum(
        Loaded loaded,
        Guid? propertyId,
        Func<FactKind, bool> kind,
        bool previous
    ) =>
        loaded
            .Facts.Where(fact =>
                kind(fact.Kind)
                && fact.Prior == (previous ? 1 : 0)
                && (propertyId is null || fact.PropertyId == propertyId)
            )
            .Sum(fact => fact.Sum);

    private static RevenueFiguresDto RevenueOf(
        Loaded loaded,
        Guid? propertyId,
        PaymentMethod? method,
        bool previous
    ) =>
        RevenueFiguresDto.Of(
            Sum(
                loaded,
                propertyId,
                kind => FactKinds.IsCollected(kind) && Matches(kind, method),
                previous
            ),
            Sum(
                loaded,
                propertyId,
                kind => FactKinds.IsRefunded(kind) && Matches(kind, method),
                previous
            )
        );

    private static bool Matches(FactKind kind, PaymentMethod? method) =>
        method is null || FactKinds.IsBankTransfer(kind) == (method == PaymentMethod.BankTransfer);

    private static long InvoicedOf(Loaded loaded, Guid? propertyId, bool previous) =>
        Sum(loaded, propertyId, kind => kind == FactKind.Invoiced, previous);

    private static FinancialFiguresDto FiguresOf(Loaded loaded, Guid propertyId, bool previous)
    {
        var debt = loaded.Debt.FirstOrDefault(row => row.PropertyId == propertyId);
        var deposits = loaded.Deposits.FirstOrDefault(row => row.PropertyId == propertyId);
        var unallocated = loaded.Unallocated.FirstOrDefault(row => row.PropertyId == propertyId);
        return new(
            RevenueOf(loaded, propertyId, null, previous),
            InvoicedOf(loaded, propertyId, previous),
            new(
                debt?.Count ?? 0,
                debt?.Outstanding ?? 0,
                debt?.Overdue ?? 0,
                (debt?.Outstanding ?? 0) - (debt?.Overdue ?? 0)
            ),
            new(deposits?.Count ?? 0, deposits?.Total ?? 0),
            new(unallocated?.Count ?? 0, unallocated?.Total ?? 0)
        );
    }

    private static RevenueComparisonDto ComparisonOf(Loaded loaded, FinancialFiguresDto totals)
    {
        var before = RevenueOf(loaded, null, null, previous: true);
        return new(
            PeriodChangeDto.Of(totals.Revenue.Gross, before.Gross),
            PeriodChangeDto.Of(totals.Revenue.Refunded, before.Refunded),
            PeriodChangeDto.Of(totals.Revenue.Net, before.Net),
            PeriodChangeDto.Of(totals.Invoiced, InvoicedOf(loaded, null, true))
        );
    }
}
