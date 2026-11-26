using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Auditing;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetRoomStatusCommand(
    Guid PropertyId,
    Guid RoomId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<RoomDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation =>
        Reactivate ? RoomAuditDefinitions.Reactivate : RoomAuditDefinitions.Deactivate;
    public Guid? AuditResourceId => RoomId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
