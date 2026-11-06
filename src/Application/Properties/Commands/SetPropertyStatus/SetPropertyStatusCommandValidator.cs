using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

public sealed class SetPropertyStatusCommandValidator : AbstractValidator<SetPropertyStatusCommand>
{
    public SetPropertyStatusCommandValidator()
    {
        RuleFor(command => command.Reason)
            .Must(reason =>
                !string.IsNullOrWhiteSpace(reason)
                && TextRules.FitsAfterTrimming(reason, BusinessReasonRules.MaxLength)
            )
            .WithMessage(_ => PropertyMessages.LifecycleReasonRequired)
            .Must(reason => reason is not null && TextRules.HasNoControlCharacters(reason))
            .WithMessage(_ => PropertyMessages.ReasonControlCharacters);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
