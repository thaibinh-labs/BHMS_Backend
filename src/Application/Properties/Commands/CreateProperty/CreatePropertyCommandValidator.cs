using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

public sealed class CreatePropertyCommandValidator : AbstractValidator<CreatePropertyCommand>
{
    public CreatePropertyCommandValidator()
    {
        RuleFor(command => command.Code)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage("Code is required.")
            .Must(value => FitsAfterTrimming(value, BusinessCode.MaxLength))
            .WithMessage($"Code must not exceed {BusinessCode.MaxLength} characters.")
            .Must(HasNoControlCharacters)
            .WithMessage("Code cannot contain control characters.")
            .OverridePropertyName("code");

        RuleFor(command => command.Name)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage("Name is required.")
            .Must(value => FitsAfterTrimming(value, Property.NameMaxLength))
            .WithMessage($"Name must not exceed {Property.NameMaxLength} characters.")
            .Must(HasNoControlCharacters)
            .WithMessage("Name cannot contain control characters.")
            .OverridePropertyName("name");

        RuleFor(command => command.Address)
            .Must(value => FitsAfterTrimming(value, Property.AddressMaxLength))
            .WithMessage($"Address must not exceed {Property.AddressMaxLength} characters.")
            .Must(HasNoControlCharacters)
            .WithMessage("Address cannot contain control characters.")
            .OverridePropertyName("address");

        RuleFor(command => command.Description)
            .Must(value => FitsAfterTrimming(value, Property.DescriptionMaxLength))
            .WithMessage($"Description must not exceed {Property.DescriptionMaxLength} characters.")
            .Must(HasNoControlCharacters)
            .WithMessage("Description cannot contain control characters.")
            .OverridePropertyName("description");
    }

    private static bool FitsAfterTrimming(string? value, int maxLength)
    {
        return value is null || value.Trim().Length <= maxLength;
    }

    private static bool HasNoControlCharacters(string? value)
    {
        return value is null || !value.Any(char.IsControl);
    }
}
