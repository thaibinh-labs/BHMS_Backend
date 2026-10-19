using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandValidator : AbstractValidator<CreateFloorCommand>
{
    public CreateFloorCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).NotEmpty();
        RuleFor(command => command.Code)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= BusinessCode.MaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Floor.NameMaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.DisplayOrder).Must(value => value is null || value >= 0);
    }
}
