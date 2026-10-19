using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandValidator : AbstractValidator<CreateBuildingCommand>
{
    public CreateBuildingCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.Code)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= BusinessCode.MaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.Name)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Building.NameMaxLength
                && !value.Any(char.IsControl)
            );
    }
}
