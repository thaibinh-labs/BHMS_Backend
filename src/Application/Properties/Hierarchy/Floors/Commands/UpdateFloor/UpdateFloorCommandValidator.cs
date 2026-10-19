using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

public sealed class UpdateFloorCommandValidator : AbstractValidator<UpdateFloorCommand>
{
    public UpdateFloorCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).NotEmpty();
        RuleFor(command => command.FloorId).NotEmpty();
        RuleFor(command => command.Version).GreaterThan(0u);
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Floor.NameMaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.DisplayOrder).Must(value => value is null || value >= 0);
    }
}
