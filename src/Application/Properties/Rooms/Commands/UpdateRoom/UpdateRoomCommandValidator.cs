using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;

public sealed class UpdateRoomCommandValidator : AbstractValidator<UpdateRoomCommand>
{
    public UpdateRoomCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.RoomId).NotEmpty();
        RuleFor(command => command.Version).GreaterThan(0u);
        RuleFor(command => command.TypeLabel)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= Room.TypeLabelMaxLength
                && !value.Any(char.IsControl)
            );
        RuleFor(command => command.Area).Must(Room.IsValidArea);
        RuleFor(command => command.CurrentRentalAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Capacity).GreaterThanOrEqualTo(1);
        RuleFor(command => command.BuildingId).Must(value => value != Guid.Empty);
        RuleFor(command => command.FloorId)
            .Must(value => value != Guid.Empty)
            .Must((command, value) => value is null || command.BuildingId is not null)
            .WithMessage("A Floor requires a Building.");
    }
}
