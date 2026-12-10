using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Invoices.Commands.CreateSettlementInvoice;

public sealed class CreateSettlementInvoiceCommandValidator
    : AbstractValidator<CreateSettlementInvoiceCommand>
{
    public CreateSettlementInvoiceCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
