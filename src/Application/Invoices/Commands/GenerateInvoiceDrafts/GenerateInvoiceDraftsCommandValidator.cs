using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.GenerateInvoiceDrafts;

public sealed class GenerateInvoiceDraftsCommandValidator
    : AbstractValidator<GenerateInvoiceDraftsCommand>
{
    public const int MaxContracts = 100;

    public GenerateInvoiceDraftsCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Month)
            .Must(month => InvoiceValues.TryParseMonth(month, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.ContractIds)
            .NotNull()
            .Must(ids => ids is { Count: > 0 and <= MaxContracts })
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleForEach(command => command.ContractIds)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
