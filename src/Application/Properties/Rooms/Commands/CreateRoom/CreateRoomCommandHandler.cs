using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;

public sealed class CreateRoomCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<CreateRoomCommand, Result<RoomDto>>
{
    public Task<Result<RoomDto>> Handle(
        CreateRoomCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(Result<RoomDto>.Failure(ApplicationErrors.Unauthenticated()));
        }
        var execution = new MutationExecution<Room, Result<RoomDto>>(
            MutationProfile.Properties,
            MutateAsync,
            entity => Result<RoomDto>.Success(mapper.Map<RoomDto>(entity))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.RoomNormalizedCodeUnique
                )
                    ? ApplicationErrors.Duplicate(
                        "A Room with the same code already exists in this Property.",
                        AuditReasonCode.RoomDuplicateCode
                    )
                    : null,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Room>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var parent = await HierarchyMutationAccess.LoadPropertyAsync(
                context,
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                token
            );
            if (parent.IsFailure)
            {
                return Result<Room>.Failure(parent.Error);
            }
            var property = parent.Value;
            Building? building = null;
            Floor? floor = null;
            if (request.BuildingId is { } buildingId)
            {
                building = await context.Buildings.SingleOrDefaultAsync(
                    candidate => candidate.Id == buildingId && candidate.PropertyId == property.Id,
                    token
                );
                if (building is null)
                {
                    return Result<Room>.Failure(
                        ApplicationErrors.NotFound(
                            "Building",
                            buildingId,
                            AuditReasonCode.TargetNotFound
                        )
                    );
                }
            }
            if (request.FloorId is { } floorId)
            {
                floor = await context.Floors.SingleOrDefaultAsync(
                    candidate =>
                        candidate.Id == floorId
                        && candidate.PropertyId == property.Id
                        && candidate.BuildingId == request.BuildingId,
                    token
                );
                if (floor is null)
                {
                    return Result<Room>.Failure(
                        ApplicationErrors.NotFound("Floor", floorId, AuditReasonCode.TargetNotFound)
                    );
                }
            }
            if (
                property.Status != PropertyStatus.Active
                || (building is not null && building.Status != PropertyStatus.Active)
                || (floor is not null && floor.Status != PropertyStatus.Active)
            )
            {
                return Result<Room>.Failure(
                    ApplicationErrors.Lifecycle(
                        "All selected Room ancestors must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var room = Room.Create(
                property.Id,
                building?.Id,
                floor?.Id,
                request.Code,
                request.TypeLabel,
                request.Area,
                Money.Create(request.CurrentRentalAmount),
                request.Capacity,
                RoomStatusExtensions.FromCanonicalValue(request.Status)
            );
            context.Rooms.Add(room);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    room.Id,
                    property.Id,
                    [
                        RoomAuditDefinitions.Code.Change(null, room.Code.Value),
                        RoomAuditDefinitions.Status.Change(null, room.Status.ToCanonicalValue()),
                    ]
                )
            );
            return Result<Room>.Success(room);
        }
    }
}
