using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.CloseContract;

/// <summary>
/// Administrative closure of an active Contract: it ends, its stays end or are cancelled, and the
/// Room goes to <see cref="RoomTarget"/>. The held deposit and any Debt stay untouched.
/// </summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record CloseContractCommand(
    Guid PropertyId,
    Guid ContractId,
    DateOnly ActualEndDate,
    string RoomTarget,
    string Reason,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Close;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
