namespace BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;

public sealed class SetRoomStatusCommandValidator : AbstractValidator<SetRoomStatusCommand>
{
    public SetRoomStatusCommandValidator()
    {
        RuleFor(command => command.PropertyId).NotEmpty();
        RuleFor(command => command.RoomId).NotEmpty();
        RuleFor(command => command.Version).GreaterThan(0u);
        RuleFor(command => command.Reason)
            .Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= 500
                && !value.Any(char.IsControl)
            );
    }
}
