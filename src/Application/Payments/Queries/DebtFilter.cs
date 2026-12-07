using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Payments.Queries;

/// <summary>The filters the debt list and its totals share.</summary>
public interface IDebtFilter
{
    Guid PropertyId { get; }
    Guid? ContractId { get; }
    string? RoomCode { get; }
    bool? OverdueOnly { get; }
    string? Recipient { get; }
    DateOnly? DueFrom { get; }
    DateOnly? DueTo { get; }
    long? MinOutstanding { get; }
    long? MaxOutstanding { get; }
}

/// <summary>
/// An issued invoice with what has been allocated to it; debt is always derived from this. Built
/// with member initialization so EF Core can still filter, sort and page after the projection.
/// </summary>
internal sealed record DebtItem
{
    public required Guid InvoiceId { get; init; }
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

internal static class DebtFilter
{
    /// <summary>Issued invoices that still owe money, narrowed by the filter.</summary>
    internal static IQueryable<DebtItem> Open(
        IApplicationDbContext context,
        IDebtFilter filter,
        DateOnly today
    )
    {
        var invoices = context
            .Invoices.AsNoTracking()
            .Where(invoice =>
                invoice.PropertyId == filter.PropertyId && invoice.Status == InvoiceStatus.Issued
            );
        if (filter.ContractId is { } contractId)
        {
            invoices = invoices.Where(invoice => invoice.ContractId == contractId);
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
        var items = invoices
            .Select(invoice => new DebtItem
            {
                InvoiceId = invoice.Id,
                Code = invoice.Code!,
                ContractId = invoice.ContractId,
                ContractCode = invoice.ContractCode,
                RoomCode = invoice.RoomCode,
                RecipientName = invoice.RecipientName,
                Month = invoice.Month,
                DueDate = invoice.DueDate,
                Total = (invoice.OriginalTotal ?? 0) + invoice.AdjustmentTotal,
                Paid =
                    context
                        .PaymentAllocations.Where(allocation => allocation.InvoiceId == invoice.Id)
                        .Sum(allocation => (long?)allocation.Amount)
                    ?? 0,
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
