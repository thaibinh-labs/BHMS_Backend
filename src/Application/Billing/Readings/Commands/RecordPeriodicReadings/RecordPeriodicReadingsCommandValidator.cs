using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Readings.Commands.RecordPeriodicReadings;

public sealed class RecordPeriodicReadingsCommandValidator
    : AbstractValidator<RecordPeriodicReadingsCommand>
{
    public RecordPeriodicReadingsCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BillingPeriodId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Readings)
            .Must(rows => rows is { Count: > 0 and <= RecordPeriodicReadingsCommand.MaxRows })
            .WithMessage(_ =>
                MessageText.Format(
                    CommonMessages.InclusiveRange,
                    1,
                    RecordPeriodicReadingsCommand.MaxRows
                )
            );
        RuleForEach(command => command.Readings)
            .Must(row => row is not null && row.MeterId != Guid.Empty && row.Value >= 0)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
