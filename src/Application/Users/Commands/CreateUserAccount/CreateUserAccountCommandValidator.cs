namespace BHMS_Backend.Application.Users;

public sealed class CreateUserAccountCommandValidator : AbstractValidator<CreateUserAccountCommand>
{
    public CreateUserAccountCommandValidator()
    {
        RuleFor(command => command.Profile).NotNull().OverridePropertyName("profile");
        RuleFor(command => command.Credentials).NotNull().OverridePropertyName("credentials");
        RuleFor(command => command.Access).NotNull().OverridePropertyName("access");
        RuleFor(command => command.Reason).AccountText("reason", 500);

        When(
            command => command.Profile is not null,
            () =>
            {
                RuleFor(command => command.Profile.DisplayName).AccountText("displayName", 200);
                RuleFor(command => command.Profile.LoginIdentifier)
                    .AccountText("profile.loginIdentifier", 256);
                RuleFor(command =>
                        command.Profile.LoginIdentifier == null
                            ? null
                            : command.Profile.LoginIdentifier.Trim()
                    )
                    .EmailAddress()
                    .WithMessage("A valid email login identifier is required.")
                    .OverridePropertyName("profile.loginIdentifier");
            }
        );
        When(
            command => command.Credentials is not null,
            () =>
            {
                RuleFor(command => command.Credentials.InitialPassword)
                    .RequiredPassword("credentials.initialPassword");
            }
        );
        When(
            command => command.Access is not null,
            () =>
            {
                RuleFor(command => command.Access.Assignments)
                    .NotNull()
                    .OverridePropertyName("access.assignments");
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
                            .WithMessage("Each assignment and its extra capabilities are required.")
                            .OverridePropertyName("access.assignments");
                    }
                );
            }
        );
    }
}
