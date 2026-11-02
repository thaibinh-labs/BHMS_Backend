using BHMS_Backend.Application.Properties.Messages;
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
            .Must((command, value) => Room.HasPairedLocation(command.BuildingId, value))
            .WithMessage(_ => PropertyMessages.RoomLocationPairRequired);
        RuleFor(command => command.Code).Must(value => BusinessCode.IsValid(value));
        RuleFor(command => command.TypeLabel).Must(value => Room.IsValidTypeLabel(value));
        RuleFor(command => command.Area).Must(Room.IsValidArea);
        RuleFor(command => command.CurrentRentalAmount).GreaterThanOrEqualTo(Money.MinimumAmount);
        RuleFor(command => command.Capacity).GreaterThanOrEqualTo(Room.MinimumCapacity);
        RuleFor(command => command.Status)
            .Must(value =>
                RoomStatusExtensions.TryFromCanonicalValue(value, out var status)
                && Room.IsAllowedInitialStatus(status)
            );
    }
}
