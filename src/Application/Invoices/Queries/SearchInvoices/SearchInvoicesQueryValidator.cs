using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Queries.SearchInvoices;

public sealed class SearchInvoicesQueryValidator : AbstractValidator<SearchInvoicesQuery>
{
    public SearchInvoicesQueryValidator()
    {
        Include(new PageRequestValidator<SearchInvoicesQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Code)
            .Must(value => TextRules.FitsAfterTrimming(value, 64))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.RoomCode)
            .Must(value => TextRules.FitsAfterTrimming(value, 64))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Recipient)
            .Must(value => TextRules.FitsAfterTrimming(value, 200))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Month)
            .Must(value => value is null || InvoiceValues.TryParseMonth(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value => value is null || InvoiceValues.Statuses.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query)
            .Must(query =>
                query.DueFrom is null || query.DueTo is null || query.DueFrom <= query.DueTo
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
