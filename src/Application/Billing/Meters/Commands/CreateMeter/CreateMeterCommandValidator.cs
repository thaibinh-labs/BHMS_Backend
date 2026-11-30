using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Meters.Commands.CreateMeter;

public sealed class CreateMeterCommandValidator : AbstractValidator<CreateMeterCommand>
{
    public CreateMeterCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Code)
            .Must(value => BusinessCode.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Serial)
            .Must(Meter.IsValidSerial)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Note)
            .Must(Meter.IsValidNote)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Utility)
            .Must(value => MeterValueExtensions.TryParseUtility(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Kind)
            .Must(value => MeterValueExtensions.TryParseKind(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.RoomIds)
            .Must(
                (command, roomIds) =>
                    roomIds is not null
                    && (
                        !MeterValueExtensions.TryParseKind(command.Kind, out var kind)
                        || Meter.IsValidCoverage(kind, roomIds)
                    )
            )
            .WithMessage(_ => BillingMessages.MeterCoverageInvalid);
        RuleFor(command => command.InitialReadingValue)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
    }
}
