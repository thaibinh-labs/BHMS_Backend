using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;

public sealed class CreateRoomCommandValidator : AbstractValidator<CreateRoomCommand>
{
    public CreateRoomCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.BuildingId).Must(value => value != Guid.Empty);
        RuleFor(command => command.FloorId)
            .Must(value => value != Guid.Empty)
            .Must((command, value) => !value.HasValue || command.BuildingId.HasValue)
            .WithMessage("A Floor requires a Building.");
        RuleFor(command => command.Code)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= BusinessCode.MaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.TypeLabel)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Room.TypeLabelMaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.Area).Must(Room.IsValidArea);
        RuleFor(command => command.CurrentRentalAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Capacity).GreaterThanOrEqualTo(1);
        RuleFor(command => command.Status).Must(value => value is "available" or "inactive");
    }
}
