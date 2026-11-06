using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandValidator : AbstractValidator<CreateBuildingCommand>
{
    public CreateBuildingCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Code)
            .Must(value => BusinessCode.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Name)
            .Must(value => TextRules.IsRequired(value, Building.NameMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
