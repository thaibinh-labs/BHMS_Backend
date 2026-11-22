using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.RecordDeposit;

public sealed class RecordDepositCommandValidator : AbstractValidator<RecordDepositCommand>
{
    public RecordDepositCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Amount)
            .GreaterThanOrEqualTo(1)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.CollectedOn)
            .Must(date => date <= BusinessCalendar.Today(timeProvider.GetUtcNow()))
            .WithMessage(_ => ContractMessages.DateAfterToday);
        RuleFor(command => command.Method)
            .Must(DepositMethod.IsValid)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Reference)
            .Must(value => TextRules.FitsAfterTrimming(value, ContractDeposit.ReferenceMaxLength))
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, ContractDeposit.ReferenceMaxLength)
            )
            .Must(value => TextRules.HasNoControlCharacters(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Reference)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => ContractMessages.DepositReferenceRequired)
            .When(command => command.Method == DepositMethod.BankTransfer);
    }
}
