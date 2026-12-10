using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Payments.Queries;

/// <summary>The filters the debt list and its totals share, whatever Properties they span.</summary>
public interface IDebtCriteria
{
    Guid? ContractId { get; }

    /// <summary>An exact Room; the single-Property routes do not filter by it.</summary>
    Guid? RoomId => null;

    string? RoomCode { get; }
    bool? OverdueOnly { get; }
    string? Recipient { get; }
    DateOnly? DueFrom { get; }
    DateOnly? DueTo { get; }
    long? MinOutstanding { get; }
    long? MaxOutstanding { get; }
}

/// <summary>The debt filters of the single-Property routes.</summary>
public interface IDebtFilter : IDebtCriteria
{
    Guid PropertyId { get; }
}

/// <summary>
/// An issued invoice with what has been allocated to it; debt is always derived from this. Built
/// with member initialization so EF Core can still filter, sort and page after the projection.
/// </summary>
internal sealed record DebtItem
{
    public required Guid InvoiceId { get; init; }
    public required Guid PropertyId { get; init; }
    public required Guid RoomId { get; init; }
    public required string Code { get; init; }
    public required Guid ContractId { get; init; }
    public required string ContractCode { get; init; }
    public required string RoomCode { get; init; }
    public required string RecipientName { get; init; }
    public required DateOnly Month { get; init; }
    public required DateOnly DueDate { get; init; }
    public required long Total { get; init; }
    public required long Paid { get; init; }
}

/// <summary>No filter beyond the Properties in scope.</summary>
internal sealed class NoDebtCriteria : IDebtCriteria
{
    internal static NoDebtCriteria Instance { get; } = new();

    public Guid? ContractId => null;
    public string? RoomCode => null;
    public bool? OverdueOnly => null;
    public string? Recipient => null;
    public DateOnly? DueFrom => null;
    public DateOnly? DueTo => null;
    public long? MinOutstanding => null;
    public long? MaxOutstanding => null;
}

internal static class DebtFilter
{
    internal static IQueryable<DebtItem> Open(
        IApplicationDbContext context,
        IDebtFilter filter,
        DateOnly today
    ) => Open(context, ReportScope.Of(filter.PropertyId), filter, today);

    /// <summary>Issued invoices of the Properties in scope that still owe money.</summary>
    internal static IQueryable<DebtItem> Open(
        IApplicationDbContext context,
        ReportScope scope,
        IDebtCriteria filter,
        DateOnly today
    )
    {
        var invoices = scope
            .Apply(context.Invoices.AsNoTracking(), invoice => invoice.PropertyId)
            .Where(invoice => invoice.Status == InvoiceStatus.Issued);
        if (filter.ContractId is { } contractId)
        {
            invoices = invoices.Where(invoice => invoice.ContractId == contractId);
        }
        if (filter.RoomId is { } roomId)
        {
            invoices = invoices.Where(invoice => invoice.RoomId == roomId);
        }
        if (filter.RoomCode?.Trim() is { Length: > 0 } roomCode)
        {
            var upper = roomCode.ToUpperInvariant();
            invoices = invoices.Where(invoice => invoice.RoomCode.ToUpper().Contains(upper));
        }
        if (filter.OverdueOnly == true)
        {
            invoices = invoices.Where(invoice => invoice.DueDate < today);
        }
        if (filter.Recipient?.Trim() is { Length: > 0 } recipient)
        {
            var upper = recipient.ToUpperInvariant();
            invoices = invoices.Where(invoice => invoice.RecipientName.ToUpper().Contains(upper));
        }
        if (filter.DueFrom is { } dueFrom)
        {
            invoices = invoices.Where(invoice => invoice.DueDate >= dueFrom);
        }
        if (filter.DueTo is { } dueTo)
        {
            invoices = invoices.Where(invoice => invoice.DueDate <= dueTo);
        }
        var items = (
            scope.IsGlobal
                ? InvoiceBalances.OfScan(context, invoices)
                : InvoiceBalances.Of(context, invoices)
        )
            .Select(balance => new DebtItem
            {
                InvoiceId = balance.Invoice.Id,
                PropertyId = balance.Invoice.PropertyId,
                RoomId = balance.Invoice.RoomId,
                Code = balance.Invoice.Code!,
                ContractId = balance.Invoice.ContractId,
                ContractCode = balance.Invoice.ContractCode,
                RoomCode = balance.Invoice.RoomCode,
                RecipientName = balance.Invoice.RecipientName,
                Month = balance.Invoice.Month,
                DueDate = balance.Invoice.DueDate,
                Total = balance.Total,
                Paid = balance.Paid,
            })
            .Where(item => item.Total > item.Paid);
        if (filter.MinOutstanding is { } min)
        {
            items = items.Where(item => item.Total - item.Paid >= min);
        }
        if (filter.MaxOutstanding is { } max)
        {
            items = items.Where(item => item.Total - item.Paid <= max);
        }
        return items;
    }
}

internal sealed class DebtFilterValidator<T> : AbstractValidator<T>
    where T : IDebtFilter
{
    public DebtFilterValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        Include(new DebtCriteriaValidator<T>());
    }
}

internal sealed class DebtCriteriaValidator<T> : AbstractValidator<T>
    where T : IDebtCriteria
{
    public DebtCriteriaValidator()
    {
        RuleFor(query => query.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.RoomCode)
            .Must(value => TextRules.FitsAfterTrimming(value, 64))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Recipient)
            .Must(value => TextRules.FitsAfterTrimming(value, 200))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.DueTo)
            .Must(
                (query, dueTo) => dueTo is null || query.DueFrom is null || dueTo >= query.DueFrom
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.MinOutstanding)
            .Must(value => value is null or >= 0)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.MaxOutstanding)
            .Must((query, max) => max is null || max >= (query.MinOutstanding ?? 0))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
