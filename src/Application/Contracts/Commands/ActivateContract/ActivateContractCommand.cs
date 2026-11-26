using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.ActivateContract;

/// <summary>
/// Signs and activates a pending Contract in one transaction: the Contract, its deposit, the
/// Occupancies and the Room change together or not at all. A move-in date moves everyone in now
/// (the Room becomes occupied); without it the Room waits as pending move-in.
/// </summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record ActivateContractCommand(
    Guid PropertyId,
    Guid ContractId,
    DateOnly SignedOn,
    DateOnly? MoveInDate,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Activate;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;

    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ContractConstraintNames.ContractOneActivePerRoom] = ContractErrors.RoomNotAvailable,
        };
}
