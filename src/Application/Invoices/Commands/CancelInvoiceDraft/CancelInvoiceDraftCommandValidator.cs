using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.CancelInvoiceDraft;

public sealed class CancelInvoiceDraftCommandValidator
    : AbstractValidator<CancelInvoiceDraftCommand>
{
    public CancelInvoiceDraftCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.InvoiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Reason)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => CommonMessages.ValueRequired);
        RuleFor(command => command.Reason)
            .Must(value =>
                TextRules.IsRequired(value, Invoice.CancelReasonMaxLength, allowNewlines: true)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid)
            .When(command => !string.IsNullOrWhiteSpace(command.Reason));
    }
}
