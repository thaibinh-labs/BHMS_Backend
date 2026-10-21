using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;

public sealed class SetRoomStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<SetRoomStatusCommand, Result<RoomDto>>
{
    public Task<Result<RoomDto>> Handle(
        SetRoomStatusCommand request,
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
            if (request.Reactivate)
            {
                var branch = await RoomMutationAccess.ValidateActiveBranchAsync(
                    context,
                    room.PropertyId,
                    room.BuildingId,
                    room.FloorId,
                    token
                );
                if (branch.IsFailure)
                {
                    return Result<Room>.Failure(branch.Error);
                }
            }
            var before = room.Status.ToCanonicalValue();
            var transition = request.Reactivate ? room.Reactivate() : room.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Room>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The Room cannot make the requested lifecycle transition.",
                        AuditReasonCode.RoomLifecycleConflict
                    )
                );
            }
            context.SetOriginalRoomVersion(room, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    room.Id,
                    room.PropertyId,
                    [RoomAuditDefinitions.Status.Change(before, room.Status.ToCanonicalValue())],
                    businessReason: request.Reason.Trim(),
                    resourceReference: room.Code.Value
                )
            );
            return Result<Room>.Success(room);
        }
    }
}
