using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;

public sealed class SetTenantAttachmentCommandValidator
    : AbstractValidator<SetTenantAttachmentCommand>
{
    public SetTenantAttachmentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Side)
            .Must(value => AttachmentSide.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Length)
            .GreaterThan(0)
            .WithMessage(_ => TenantMessages.FileEmpty)
            .LessThanOrEqualTo(TenantAttachment.MaxSize)
            .WithMessage(_ => TenantMessages.FileTooLarge)
            .OverridePropertyName(TenantFields.File);
    }
}
