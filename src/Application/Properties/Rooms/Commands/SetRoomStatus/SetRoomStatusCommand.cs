using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;

[Audited(AuditAction.DeactivateRoom, Reactivation = AuditAction.ReactivateRoom)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetRoomStatusCommand(
    Guid PropertyId,
    Guid RoomId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<RoomDto>>, IPropertyRequest, ITransactionalRequest;
