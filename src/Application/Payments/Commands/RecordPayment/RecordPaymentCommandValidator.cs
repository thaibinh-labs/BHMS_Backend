using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Commands.RecordPayment;

public sealed class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Amount)
            .GreaterThan(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Method)
            .Must(value => PaymentValues.Methods.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Note)
            .Must(Payment.IsValidNote)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Allocations).SetValidator(new AllocationListValidator());
    }
}
