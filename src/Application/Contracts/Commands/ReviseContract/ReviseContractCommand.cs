using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.ReviseContract;

/// <summary>Pending signature back to draft, to correct the terms (BR-CONTRACT-011).</summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record ReviseContractCommand(Guid PropertyId, Guid ContractId, uint Version)
    : IRequest<Result<ContractUpdatedDto>>,
        IPropertyRequest,
        IAuditedRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Revise;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
