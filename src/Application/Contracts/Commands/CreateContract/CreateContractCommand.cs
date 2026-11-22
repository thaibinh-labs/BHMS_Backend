using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.CreateContract;

/// <summary>
/// Starts a draft. A missing <see cref="RentAmount"/> copies the Room's current price; the draft
/// then keeps its own snapshot (REQ-CONTRACT-004).
/// </summary>
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record CreateContractCommand(
    Guid PropertyId,
    Guid RoomId,
    DateOnly StartDate,
    Guid PrimaryContractHolderTenantId,
    DateOnly? PlannedEndDate = null,
    long? RentAmount = null,
    int? BillingDay = null,
    string? ChargeStartBasis = null,
    long? AgreedDepositAmount = null,
    string? TextTerms = null,
    string? Note = null
) : IRequest<Result<ContractCreatedDto>>, IPropertyRequest, IAuditedRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.Create;
    public Guid? AuditResourceId => null;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
