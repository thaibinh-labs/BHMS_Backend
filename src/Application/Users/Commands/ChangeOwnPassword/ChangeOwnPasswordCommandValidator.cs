namespace BHMS_Backend.Application.Users;

public sealed class ChangeOwnPasswordCommandValidator : AbstractValidator<ChangeOwnPasswordCommand>
{
    public ChangeOwnPasswordCommandValidator()
    {
        RuleFor(command => command.CurrentPassword).RequiredPassword("currentPassword");
        RuleFor(command => command.NewPassword).RequiredPassword("newPassword");
    }
}
