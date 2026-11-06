using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandValidator : AbstractValidator<UpdatePropertyCommand>
{
    public UpdatePropertyCommandValidator()
    {
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && TextRules.FitsAfterTrimming(value, Property.NameMaxLength)
            )
            .WithMessage(_ => PropertyMessages.UpdatedNameRequired)
            .Must(value => value is not null && TextRules.HasNoControlCharacters(value))
            .WithMessage(_ => PropertyMessages.NameControlCharacters);
        RuleFor(command => command.Address)
            .Must(value => TextRules.FitsAfterTrimming(value, Property.AddressMaxLength))
            .WithMessage(_ => PropertyMessages.UpdatedAddressTooLong)
            .Must(value => TextRules.HasNoControlCharacters(value))
            .WithMessage(_ => PropertyMessages.AddressControlCharacters);
        RuleFor(command => command.Description)
            .Must(value => TextRules.FitsAfterTrimming(value, Property.DescriptionMaxLength))
            .WithMessage(_ => PropertyMessages.UpdatedDescriptionTooLong)
            .Must(value => TextRules.HasNoControlCharacters(value))
            .WithMessage(_ => PropertyMessages.DescriptionControlCharacters);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
