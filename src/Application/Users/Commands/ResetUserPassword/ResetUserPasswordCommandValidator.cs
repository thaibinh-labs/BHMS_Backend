using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Users;

public sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator()
    {
        RuleFor(command => command.NewPassword).RequiredPassword(UserAccountFields.NewPassword);
        RuleFor(command => command.Reason)
            .AccountText(UserAccountFields.Reason, BusinessReasonRules.MaxLength);
    }
}
