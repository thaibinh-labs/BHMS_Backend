using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;

public sealed class CreateRoomCommandValidator : AbstractValidator<CreateRoomCommand>
{
    public CreateRoomCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BuildingId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.FloorId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid)
            .Must((command, value) => Room.HasPairedLocation(command.BuildingId, value))
            .WithMessage(_ => PropertyMessages.RoomLocationPairRequired);
        RuleFor(command => command.Code)
            .Must(value => BusinessCode.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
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
        RuleFor(command => command.Status)
            .Must(value =>
                RoomStatusExtensions.TryFromCanonicalValue(value, out var status)
                && Room.IsAllowedInitialStatus(status)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
