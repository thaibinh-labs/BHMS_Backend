using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Payments.Commands.AllocatePayment;

public sealed class AllocatePaymentCommandValidator : AbstractValidator<AllocatePaymentCommand>
{
    public AllocatePaymentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.PaymentId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Allocations)
            .Must(list => list.Count > 0)
            .WithMessage(_ => CommonMessages.ValueRequired);
        RuleFor(command => command.Allocations).SetValidator(new AllocationListValidator());
    }
}
