namespace BHMS_Backend.Application.Users;

public sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator()
    {
        RuleFor(command => command.NewPassword).RequiredPassword("newPassword");
        RuleFor(command => command.Reason).AccountText("reason", 500);
    }
}
