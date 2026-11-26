using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.SubmitContract;

/// <summary>Draft to pending signature. Billing day, basis and agreed deposit become required.</summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record SubmitContractCommand(Guid PropertyId, Guid ContractId, uint Version)
    : IRequest<Result<ContractUpdatedDto>>,
        IPropertyRequest,
        IAuditedRequest,
        ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Submit;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
