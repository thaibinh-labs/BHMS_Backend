using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.CloseContract;

/// <summary>
/// Administrative closure of an active Contract: it ends, its stays end or are cancelled, and the
/// Room goes to <see cref="RoomTarget"/>. A Contract that moved in records a move-out reading for
/// every Meter covering the Room. The held deposit and any Debt stay untouched.
/// </summary>
[Audited(AuditAction.CloseContract)]
[Authorize(Capabilities.ContractManage, AuthorizationScope.Property)]
public sealed record CloseContractCommand(
    Guid PropertyId,
    Guid ContractId,
    DateOnly ActualEndDate,
    string RoomTarget,
    string Reason,
    uint Version,
    IReadOnlyList<HandoverReadingInput>? Readings = null
) : IRequest<Result<ContractUpdatedDto>>, IPropertyRequest, ITransactionalRequest;
