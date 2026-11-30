using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.ReviseContract;

/// <summary>Pending signature back to draft, to correct the terms.</summary>
[Audited(AuditAction.ReviseContract)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record ReviseContractCommand(Guid PropertyId, Guid ContractId, uint Version)
    : IRequest<Result<ContractUpdatedDto>>,
        IPropertyRequest,
        ITransactionalRequest;
