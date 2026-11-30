using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;

/// <summary>One initial Occupant. A missing start means the Contract start date.</summary>
public sealed record OccupantInput(Guid TenantId, DateOnly? PlannedStartDate);

/// <summary>
/// A full replace of the members and the plan of initial Occupants of a draft. The primary holder
/// is one Tenant; <see cref="CoTenantIds"/> are the other members. Occupants may be other people.
/// </summary>
[Audited(AuditAction.SaveContractParticipants)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record SaveContractParticipantsCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid PrimaryContractHolderTenantId,
    IReadOnlyList<Guid> CoTenantIds,
    IReadOnlyList<OccupantInput> Occupants,
    uint Version
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, ITransactionalRequest;
