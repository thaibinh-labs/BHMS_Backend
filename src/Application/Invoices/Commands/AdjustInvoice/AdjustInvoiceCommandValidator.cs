using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.AdjustInvoice;

public sealed class AdjustInvoiceCommandValidator : AbstractValidator<AdjustInvoiceCommand>
{
    public AdjustInvoiceCommandValidator()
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
        RuleFor(command => command.Amount)
            .NotEqual(0)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Description)
            .Must(value => TextRules.IsRequired(value, InvoiceAdjustment.DescriptionMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Reason)
            .Must(value =>
                TextRules.IsRequired(value, InvoiceAdjustment.ReasonMaxLength, allowNewlines: true)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
