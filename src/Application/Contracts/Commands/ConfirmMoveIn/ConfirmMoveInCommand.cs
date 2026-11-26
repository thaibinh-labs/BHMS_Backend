using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;

/// <summary>
/// Confirms the actual move-in of an active Contract that was activated before anyone arrived:
/// every planned stay starts on <see cref="MoveInDate"/> and the Room becomes occupied. Everyone
/// moves in as one act.
/// </summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record ConfirmMoveInCommand(
    Guid PropertyId,
    Guid ContractId,
    DateOnly MoveInDate,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.ConfirmMoveIn;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
