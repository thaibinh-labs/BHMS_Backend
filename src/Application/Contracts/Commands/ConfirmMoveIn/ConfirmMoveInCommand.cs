using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;

/// <summary>
/// Confirms the actual move-in of an active Contract that was activated before anyone arrived:
/// every planned stay starts on <see cref="MoveInDate"/> and the Room becomes occupied. Everyone
/// moves in as one act, with a move-in reading for each Room Meter of the Room.
/// </summary>
[Audited(AuditAction.ConfirmContractMoveIn)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record ConfirmMoveInCommand(
    Guid PropertyId,
    Guid ContractId,
    DateOnly MoveInDate,
    uint Version,
    IReadOnlyList<HandoverReadingInput>? Readings = null
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, ITransactionalRequest;
