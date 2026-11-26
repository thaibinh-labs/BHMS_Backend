using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.VoidDeposit;

/// <summary>
/// Cancels a deposit that was recorded wrongly, while the Contract is a draft or pending. The
/// record stays with its reason. After activation a void is refused.
/// </summary>
[Authorize(Capabilities.DepositRecord, AuthorizationScope.Property)]
public sealed record VoidDepositCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid DepositId,
    string Reason
) : IRequest<Result<DepositRecordedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.VoidDeposit;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
