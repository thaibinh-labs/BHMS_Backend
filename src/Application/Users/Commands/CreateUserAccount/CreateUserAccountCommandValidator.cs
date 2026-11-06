using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Application.Users.Messages;

namespace BHMS_Backend.Application.Users;

public sealed class CreateUserAccountCommandValidator : AbstractValidator<CreateUserAccountCommand>
{
    public CreateUserAccountCommandValidator()
    {
        RuleFor(command => command.Profile)
            .NotNull()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .OverridePropertyName(UserAccountFields.Profile);
        RuleFor(command => command.Credentials)
            .NotNull()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .OverridePropertyName(UserAccountFields.Credentials);
        RuleFor(command => command.Access)
            .NotNull()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .OverridePropertyName(UserAccountFields.Access);
        RuleFor(command => command.Reason)
            .AccountText(UserAccountFields.Reason, BusinessReasonRules.MaxLength);

        When(
            command => command.Profile is not null,
            () =>
            {
                RuleFor(command => command.Profile.DisplayName)
                    .AccountText(
                        UserAccountFields.DisplayName,
                        UserAccountLimits.DisplayNameMaxLength
                    );
                RuleFor(command => command.Profile.LoginIdentifier)
                    .AccountText(
                        UserAccountFields.Create.LoginIdentifier,
                        UserAccountLimits.LoginIdentifierMaxLength
                    );
                RuleFor(command =>
                        command.Profile.LoginIdentifier == null
                            ? null
                            : command.Profile.LoginIdentifier.Trim()
                    )
                    .EmailAddress()
                    .WithMessage(_ => UserMessages.ValidEmailRequired)
                    .OverridePropertyName(UserAccountFields.Create.LoginIdentifier);
            }
        );
        When(
            command => command.Credentials is not null,
            () =>
            {
                RuleFor(command => command.Credentials.InitialPassword)
                    .RequiredPassword(UserAccountFields.Create.InitialPassword);
            }
        );
        When(
            command => command.Access is not null,
            () =>
            {
                RuleFor(command => command.Access.Assignments)
                    .NotNull()
                    .WithMessage(_ => CommonMessages.ValueRequired)
                    .OverridePropertyName(UserAccountFields.Create.AccessAssignments);
                When(
                    command => command.Access.Assignments is not null,
                    () =>
                    {
                        RuleFor(command => command.Access.Assignments)
                            .Must(items =>
                                items.All(item =>
                                    item is not null
                                    && item.ExtraCapabilities is not null
                                    && item.ExtraCapabilities.All(capability =>
                                        capability is not null
                                    )
                                )
                            )
                            .WithMessage(_ => UserMessages.AssignmentShapeRequired)
                            .OverridePropertyName(UserAccountFields.Create.AccessAssignments);
                    }
                );
            }
        );
    }
}
