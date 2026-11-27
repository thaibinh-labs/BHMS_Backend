using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;

/// <summary>Removes one file and deletes it from storage once the removal is committed.</summary>
[Audited(AuditAction.RemoveContractAttachment)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record RemoveContractAttachmentCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid AttachmentId
) : IRequest<Result<ContractAttachmentDto>>, IPropertyRequest, ITransactionalRequest;
