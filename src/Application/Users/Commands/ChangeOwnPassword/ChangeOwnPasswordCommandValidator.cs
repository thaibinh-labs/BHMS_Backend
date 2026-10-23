namespace BHMS_Backend.Application.Users;

public sealed class ChangeOwnPasswordCommandValidator : AbstractValidator<ChangeOwnPasswordCommand>
{
    public ChangeOwnPasswordCommandValidator()
    {
        RuleFor(command => command.CurrentPassword)
            .RequiredPassword(UserAccountFields.CurrentPassword);
        RuleFor(command => command.NewPassword).RequiredPassword(UserAccountFields.NewPassword);
    }
}
