using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.UpdateContract;

/// <summary>A full replace of a draft's editable fields, guarded by <see cref="Version"/>.</summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record UpdateContractCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid RoomId,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    long RentAmount,
    int? BillingDay,
    string? ChargeStartBasis,
    long? AgreedDepositAmount,
    string? TextTerms,
    string? Note,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Update;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
