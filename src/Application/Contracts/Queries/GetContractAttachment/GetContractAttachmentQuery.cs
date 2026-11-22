using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Queries.GetContractAttachment;

[Authorize(Capabilities.ContractRead, AuthorizationScope.Property)]
public sealed record GetContractAttachmentQuery(Guid PropertyId, Guid ContractId, Guid AttachmentId)
    : IRequest<Result<ContractAttachmentFileDto>>,
        IPropertyRequest;
