using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandValidator : AbstractValidator<CreateFloorCommand>
{
    public CreateFloorCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).NotEmpty();
        RuleFor(command => command.Code).Must(value => BusinessCode.IsValid(value));
        RuleFor(command => command.Name)
            .Must(value => TextRules.IsRequired(value, Floor.NameMaxLength));
        RuleFor(command => command.DisplayOrder).Must(value => value is null || value >= 0);
    }
}
