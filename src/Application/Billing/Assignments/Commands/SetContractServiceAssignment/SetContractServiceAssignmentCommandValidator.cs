using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Assignments.Commands.SetContractServiceAssignment;

public sealed class SetContractServiceAssignmentCommandValidator
    : AbstractValidator<SetContractServiceAssignmentCommand>
{
    public SetContractServiceAssignmentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.StartMonth)
            .Must(value => ServicePolicyVersion.TryParseMonth(value, out _))
            .WithMessage(_ => BillingMessages.MonthInvalid);
        RuleFor(command => command.Choice)
            .Must(value => ContractServiceAssignment.TryParseChoice(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.SeriesId)
            .Must(
                (command, seriesId) =>
                    !ContractServiceAssignment.TryParseChoice(command.Choice, out var choice)
                    || (choice == AssignmentChoice.Series)
                        == (seriesId is { } id && id != Guid.Empty)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
