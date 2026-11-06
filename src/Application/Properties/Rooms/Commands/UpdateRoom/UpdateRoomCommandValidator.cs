using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;

public sealed class UpdateRoomCommandValidator : AbstractValidator<UpdateRoomCommand>
{
    public UpdateRoomCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.RoomId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.TypeLabel)
            .Must(value => Room.IsValidTypeLabel(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Area)
            .Must(Room.IsValidArea)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.CurrentRentalAmount)
            .GreaterThanOrEqualTo(Money.MinimumAmount)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, Money.MinimumAmount));
        RuleFor(command => command.Capacity)
            .GreaterThanOrEqualTo(Room.MinimumCapacity)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.MinimumValue, Room.MinimumCapacity)
            );
        RuleFor(command => command.BuildingId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.FloorId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid)
            .Must((command, value) => Room.HasPairedLocation(command.BuildingId, value))
            .WithMessage(_ => PropertyMessages.RoomLocationPairRequired);
    }
}
