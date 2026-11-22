using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;

namespace BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;

public sealed class SaveContractParticipantsCommandValidator
    : AbstractValidator<SaveContractParticipantsCommand>
{
    public SaveContractParticipantsCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.PrimaryContractHolderTenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.CoTenantIds)
            .NotNull()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .Must(ids => ids.All(id => id != Guid.Empty))
            .WithMessage(_ => CommonMessages.IdentifierInvalid)
            .Must(
                (command, ids) =>
                    ids.Distinct().Count() == ids.Count
                    && !ids.Contains(command.PrimaryContractHolderTenantId)
            )
            .WithMessage(_ => ContractMessages.ParticipantsRepeated)
            .When(command => command.CoTenantIds is not null);
        RuleFor(command => command.Occupants)
            .NotNull()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .Must(occupants => occupants.All(occupant => occupant.TenantId != Guid.Empty))
            .WithMessage(_ => CommonMessages.IdentifierInvalid)
            .Must(occupants =>
                occupants.Select(occupant => occupant.TenantId).Distinct().Count()
                == occupants.Count
            )
            .WithMessage(_ => ContractMessages.ParticipantsRepeated)
            .When(command => command.Occupants is not null);
    }
}
