using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Auditing;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateRoomCommand(
    Guid PropertyId,
    Guid RoomId,
    string TypeLabel,
    decimal? Area,
    long CurrentRentalAmount,
    int Capacity,
    Guid? BuildingId,
    Guid? FloorId,
    uint Version
) : IRequest<Result<RoomDto>>, IPropertyRequest, IAuditedRequest
{
    public AuditOperationDefinition AuditOperation => RoomAuditDefinitions.Update;
    public Guid? AuditResourceId => RoomId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
