using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

public sealed class CreatePropertyCommandValidator : AbstractValidator<CreatePropertyCommand>
{
    public CreatePropertyCommandValidator()
    {
        RuleFor(command => command.Code)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => PropertyMessages.CodeRequired)
            .Must(value => TextRules.FitsAfterTrimming(value, BusinessCode.MaxLength))
            .WithMessage(_ =>
                MessageText.Format(PropertyMessages.CodeTooLong, BusinessCode.MaxLength)
            )
            .Must(TextRules.HasNoControlCharacters)
            .WithMessage(_ => PropertyMessages.CodeControlCharacters)
            .OverridePropertyName(PropertyFields.Code);

        RuleFor(command => command.Name)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => PropertyMessages.NameRequired)
            .Must(value => TextRules.FitsAfterTrimming(value, Property.NameMaxLength))
            .WithMessage(_ =>
                MessageText.Format(PropertyMessages.NameTooLong, Property.NameMaxLength)
            )
            .Must(TextRules.HasNoControlCharacters)
            .WithMessage(_ => PropertyMessages.NameControlCharacters)
            .OverridePropertyName(PropertyFields.Name);

        RuleFor(command => command.Address)
            .Must(value => TextRules.FitsAfterTrimming(value, Property.AddressMaxLength))
            .WithMessage(_ =>
                MessageText.Format(PropertyMessages.AddressTooLong, Property.AddressMaxLength)
            )
            .Must(TextRules.HasNoControlCharacters)
            .WithMessage(_ => PropertyMessages.AddressControlCharacters)
            .OverridePropertyName(PropertyFields.Address);

        RuleFor(command => command.Description)
            .Must(value => TextRules.FitsAfterTrimming(value, Property.DescriptionMaxLength))
            .WithMessage(_ =>
                MessageText.Format(
                    PropertyMessages.DescriptionTooLong,
                    Property.DescriptionMaxLength
                )
            )
            .Must(TextRules.HasNoControlCharacters)
            .WithMessage(_ => PropertyMessages.DescriptionControlCharacters)
            .OverridePropertyName(PropertyFields.Description);
    }
}
