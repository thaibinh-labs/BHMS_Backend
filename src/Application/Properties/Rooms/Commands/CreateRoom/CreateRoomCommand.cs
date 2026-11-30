using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;

[Audited(AuditAction.CreateRoom)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateRoomCommand(
    Guid PropertyId,
    Guid? BuildingId,
    Guid? FloorId,
    string Code,
    string TypeLabel,
    decimal? Area,
    long CurrentRentalAmount,
    int Capacity,
    string Status
) : IRequest<Result<RoomDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [PropertyConstraintNames.RoomNormalizedCodeUnique] = RoomErrors.DuplicateCode,
        };
}
