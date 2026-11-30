using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.SubmitContract;

/// <summary>Draft to pending signature. Billing day, basis and agreed deposit become required.</summary>
[Audited(AuditAction.SubmitContract)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record SubmitContractCommand(Guid PropertyId, Guid ContractId, uint Version)
    : IRequest<Result<ContractUpdatedDto>>,
        IPropertyRequest,
        ITransactionalRequest;
