using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

public sealed class UpdateBuildingCommandValidator : AbstractValidator<UpdateBuildingCommand>
{
    public UpdateBuildingCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).NotEmpty();
        RuleFor(command => command.Version).GreaterThan(0u);
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Building.NameMaxLength
                && !value.Any(char.IsControl)
            );
    }
}
