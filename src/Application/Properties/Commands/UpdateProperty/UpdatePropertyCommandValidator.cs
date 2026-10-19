using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandValidator : AbstractValidator<UpdatePropertyCommand>
{
    public UpdatePropertyCommandValidator()
    {
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= Property.NameMaxLength
            )
            .WithMessage("Name is required and must be within the field limit.")
            .Must(value => value is not null && !value.Any(char.IsControl))
            .WithMessage("Name cannot contain control characters.");
        RuleFor(command => command.Address)
            .Must(value => value is null || value.Trim().Length <= Property.AddressMaxLength)
            .WithMessage("Address must be within the field limit.")
            .Must(value => value is null || !value.Any(char.IsControl))
            .WithMessage("Address cannot contain control characters.");
        RuleFor(command => command.Description)
            .Must(value => value is null || value.Trim().Length <= Property.DescriptionMaxLength)
            .WithMessage("Description must be within the field limit.")
            .Must(value => value is null || !value.Any(char.IsControl))
            .WithMessage("Description cannot contain control characters.");
        RuleFor(command => command.Version).GreaterThan(0u);
    }
}
