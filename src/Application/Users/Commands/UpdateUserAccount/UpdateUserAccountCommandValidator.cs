namespace BHMS_Backend.Application.Users;

public sealed class UpdateUserAccountCommandValidator : AbstractValidator<UpdateUserAccountCommand>
{
    public UpdateUserAccountCommandValidator()
    {
        RuleFor(command => command.DisplayName).AccountText("displayName", 200);
        RuleFor(command => command.Reason).AccountText("reason", 500);
    }
}
