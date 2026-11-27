using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.AddContractAttachment;

/// <summary>
/// Adds one file to a Contract. <paramref name="Content"/> must be seekable and is read here, never
/// trusted for its type: the first bytes decide it.
/// </summary>
[Audited(AuditAction.AddContractAttachment)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record AddContractAttachmentCommand(
    Guid PropertyId,
    Guid ContractId,
    Stream Content,
    long Length
) : IRequest<Result<ContractAttachmentDto>>, IPropertyRequest, ITransactionalRequest;
