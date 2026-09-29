namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

public sealed class SetPropertyStatusCommandValidator : AbstractValidator<SetPropertyStatusCommand>
{
    public SetPropertyStatusCommandValidator()
    {
        RuleFor(command => command.Reason)
            .Must(reason => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 500)
            .WithMessage("Reason is required and must not exceed 500 characters.")
            .Must(reason => reason is not null && !reason.Any(char.IsControl))
            .WithMessage("Reason cannot contain control characters.");
        RuleFor(command => command.Version).GreaterThan(0u);
    }
}
