using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.SaveInvoiceDraft;

public sealed class SaveInvoiceDraftCommandValidator : AbstractValidator<SaveInvoiceDraftCommand>
{
    public const int MaxLines = 50;

    public SaveInvoiceDraftCommandValidator()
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
        RuleFor(command => command.Note)
            .Must(Invoice.IsValidNote)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Lines)
            .NotNull()
            .Must(lines => lines is { Count: <= MaxLines })
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleForEach(command => command.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(item => item.Kind)
                    .Must(kind =>
                        InvoiceValues.TryParseLineKind(kind, out var parsed) && parsed.IsManual()
                    )
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                line.RuleFor(item => item.Description)
                    .Must(value => TextRules.IsRequired(value, InvoiceLine.DescriptionMaxLength))
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                line.RuleFor(item => item.Reason)
                    .Must(value =>
                        TextRules.IsRequired(
                            value,
                            InvoiceLine.ReasonMaxLength,
                            allowNewlines: true
                        )
                    )
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                line.RuleFor(item => item.Amount)
                    .GreaterThan(0)
                    .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
            })
            .When(command => command.Lines is not null);
    }
}
