using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

public sealed class UpdateFloorCommandValidator : AbstractValidator<UpdateFloorCommand>
{
    public UpdateFloorCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BuildingId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.FloorId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Name)
            .Must(value => TextRules.IsRequired(value, Floor.NameMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.DisplayOrder)
            .Must(value => value is null || value >= 0)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
