using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;

public sealed class UpdateRoomCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<UpdateRoomCommand, Result<RoomDto>>
{
    public Task<Result<RoomDto>> Handle(
        UpdateRoomCommand request,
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
            room => Result<RoomDto>.Success(mapper.Map<RoomDto>(room))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);
        async Task<Result<Room>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var loaded = await RoomMutationAccess.LoadAsync(
                context,
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.RoomId,
                token
            );
            if (loaded.IsFailure)
            {
                return loaded;
            }
            var room = loaded.Value;
            if (room.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Room>(AuditReasonCode.RoomConcurrencyConflict);
            }
            var branch = await RoomMutationAccess.ValidateActiveBranchAsync(
                context,
                room.PropertyId,
                request.BuildingId,
                request.FloorId,
                token
            );
            if (branch.IsFailure)
            {
                return Result<Room>.Failure(branch.Error);
            }
            var before = RoomDetailsAuditSnapshot.Capture(room);
            room.UpdateDetails(
                request.TypeLabel,
                request.Area,
                Money.Create(request.CurrentRentalAmount),
                request.Capacity,
                request.BuildingId,
                request.FloorId
            );
            var changes = before.ChangesTo(RoomDetailsAuditSnapshot.Capture(room));
            context.SetOriginalRoomVersion(room, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    room.Id,
                    room.PropertyId,
                    changes
                )
            );
            return Result<Room>.Success(room);
        }
    }
}
