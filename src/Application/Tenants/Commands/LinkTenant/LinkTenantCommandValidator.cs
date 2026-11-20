using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Tenants.Commands.LinkTenant;

public sealed class LinkTenantCommandValidator : AbstractValidator<LinkTenantCommand>
{
    public LinkTenantCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
