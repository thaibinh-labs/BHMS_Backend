using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

public sealed class SetBuildingStatusCommandValidator : AbstractValidator<SetBuildingStatusCommand>
{
    public SetBuildingStatusCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).NotEmpty();
        RuleFor(command => command.Version).GreaterThan(0u);
        RuleFor(command => command.Reason)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= 500
                && !value.Any(char.IsControl)
            );
    }
}
