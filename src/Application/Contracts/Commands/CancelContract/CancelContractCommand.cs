using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.CancelContract;

/// <summary>
/// Cancels a draft or pending Contract with a reason. A deposit that is not voided blocks it, so
/// void the deposit first. The Room is not touched, because a draft never reserved it.
/// </summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record CancelContractCommand(
    Guid PropertyId,
    Guid ContractId,
    string Reason,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Cancel;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
