namespace BHMS_Backend.Application.Users;

public sealed class SetUserAccountStatusCommandValidator
    : AbstractValidator<SetUserAccountStatusCommand>
{
    public SetUserAccountStatusCommandValidator()
    {
        RuleFor(command => command.Reason).AccountText("reason", 500);
    }
}
