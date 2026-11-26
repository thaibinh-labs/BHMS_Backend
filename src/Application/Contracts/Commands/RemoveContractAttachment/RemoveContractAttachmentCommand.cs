using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;

/// <summary>Removes one file and deletes it from storage once the removal is committed.</summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record RemoveContractAttachmentCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid AttachmentId
)
    : IRequest<Result<ContractAttachmentDto>>,
        IPropertyRequest,
        IAuditedRequest,
        ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.RemoveAttachment;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
