using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

public sealed record UpdateRoomCommand(Guid Id, string TypeLabel, decimal? Area, long CurrentRentAmount,
    int Capacity, Guid? BuildingId, Guid? FloorId, uint Version) : IRequest<RoomDto>, IAuditedRequest
{
    public string AuditAction => "property.room.update";
    public string AuditResourceType => "Room";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => null;
    public string? AuditWorkflowReference => null;
}

public interface IRoomLifecycleCommand : IAuditedRequest
{
    Guid Id { get; }
    uint Version { get; }
    string Reason { get; }
    bool Activate { get; }
}

public sealed record DeactivateRoomCommand(Guid Id, uint Version, string Reason)
    : IRequest<RoomDto>, IRoomLifecycleCommand
{
    public bool Activate => false;
    public string AuditAction => "property.room.deactivate";
    public string AuditResourceType => "Room";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => null;
    public string? AuditWorkflowReference => null;
}

public sealed record ReactivateRoomCommand(Guid Id, uint Version, string Reason)
    : IRequest<RoomDto>, IRoomLifecycleCommand
{
    public bool Activate => true;
    public string AuditAction => "property.room.reactivate";
    public string AuditResourceType => "Room";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => null;
    public string? AuditWorkflowReference => null;
}

public sealed class UpdateRoomCommandValidator : AbstractValidator<UpdateRoomCommand>
{
    public UpdateRoomCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.TypeLabel).Cascade(CascadeMode.Stop).Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Type label is required.").Must(x => x.Trim().Length <= Room.TypeLabelMaxLength)
            .WithMessage($"Type label must not exceed {Room.TypeLabelMaxLength} characters.")
            .Must(x => !x.Any(char.IsControl))
            .WithMessage("Type label cannot contain control characters.")
            .OverridePropertyName("typeLabel");
        RuleFor(x => x.Area)
            .Must(x => !x.HasValue
                || (x.Value > 0
                    && x.Value <= 99_999_999.99m
                    && decimal.Round(x.Value, 2) == x.Value))
            .WithMessage("Area must be greater than zero and fit decimal(10,2).").OverridePropertyName("area");
        RuleFor(x => x.CurrentRentAmount).GreaterThanOrEqualTo(0).OverridePropertyName("currentRentAmount");
        RuleFor(x => x.Capacity).GreaterThanOrEqualTo(Room.CapacityMinimum).OverridePropertyName("capacity");
        RuleFor(x => x.FloorId).Must((command, floorId) => !floorId.HasValue || command.BuildingId.HasValue)
            .WithMessage("A Floor requires a Building.").OverridePropertyName("floorId");
        RuleFor(x => x.Version).GreaterThan(0u).OverridePropertyName("version");
    }
}

public sealed class DeactivateRoomCommandValidator : AbstractValidator<DeactivateRoomCommand>
{
    public DeactivateRoomCommandValidator() => RoomLifecycleValidation.Apply(this);
}

public sealed class ReactivateRoomCommandValidator : AbstractValidator<ReactivateRoomCommand>
{
    public ReactivateRoomCommandValidator() => RoomLifecycleValidation.Apply(this);
}

internal static class RoomLifecycleValidation
{
    public static void Apply<T>(AbstractValidator<T> validator) where T : IRoomLifecycleCommand
    {
        validator.RuleFor(x => x.Id).NotEmpty();
        validator.RuleFor(x => x.Version).GreaterThan(0u).OverridePropertyName("version");
        validator.RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Reason is required.").Must(x => x.Trim().Length <= 500)
            .WithMessage("Reason must not exceed 500 characters.").Must(x => !x.Any(char.IsControl))
            .WithMessage("Reason cannot contain control characters.").OverridePropertyName("reason");
    }
}

public sealed class RoomManagementService(IApplicationDbContext db, IUser user, IAccessService access,
    IPropertyScopeResolver scopeResolver, IAuditService audit, IDatabaseExceptionClassifier classifier)
{
    public Task<RoomDto> Update(UpdateRoomCommand request, CancellationToken ct) => Mutate(request, false, ct);
    public Task<RoomDto> Lifecycle(IRoomLifecycleCommand request, CancellationToken ct) => Mutate(request, true, ct);

    private async Task<RoomDto> Mutate(IAuditedRequest request, bool lifecycle, CancellationToken ct)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();
        await using var tx = await db.BeginSerializableTransactionAsync(ct);
        var actor = await access.GetAccessSnapshotAsync(actorId, ct);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
        {
            await tx.RollbackAsync(ct);
            await Deny(actor, request, AuditReasonCode.MissingCapability, ct);
            throw new ForbiddenAccessException();
        }
        var scope = await scopeResolver.ResolveAsync(actorId, ct);
        var id = request.AuditResourceId!.Value;
        var query = db.Rooms.Where(x => x.Id == id);
        if (!scope.HasGlobalAccess)
        {
            var propertyIds = scope.PropertyIds.ToArray();
            query = query.Where(x => propertyIds.Contains(x.PropertyId));
        }
        var room = await query.SingleOrDefaultAsync(ct);
        if (room is null)
        {
            await tx.RollbackAsync(ct);
            await Deny(actor, request, AuditReasonCode.TargetNotFound, ct);
            throw new NotFoundException("Room", id.ToString("D"));
        }

        var property = await db.Properties.SingleAsync(x => x.Id == room.PropertyId, ct);
        if (property.Status != PropertyStatus.Active && (lifecycle ? ((IRoomLifecycleCommand)request).Activate : true))
        {
            await tx.RollbackAsync(ct);
            await Deny(actor, request, AuditReasonCode.InactiveProperty, ct);
            throw new ConflictException(ConflictKind.Lifecycle, "An inactive Property prevents this Room operation.");
        }

        IReadOnlyCollection<AuditFieldChange> changes;
        if (!lifecycle)
        {
            var command = (UpdateRoomCommand)request;
            var parentFailure = await ValidateParents(command.BuildingId, command.FloorId, room.PropertyId, ct);
            if (parentFailure is not null)
            {
                await tx.RollbackAsync(ct);
                await Deny(actor, request, parentFailure, ct);
                throw new ConflictException(
                    ConflictKind.Lifecycle,
                    "The selected hierarchy is missing, inconsistent, or inactive.");
            }
            var before = Snapshot(room);
            room.UpdateDetails(command.TypeLabel, command.Area, command.CurrentRentAmount, command.Capacity,
                command.BuildingId, command.FloorId);
            db.SetOriginalRoomVersion(room, command.Version);
            changes = Difference(before, room);
        }
        else
        {
            var command = (IRoomLifecycleCommand)request;
            if (command.Activate)
            {
                var parentFailure = await ValidateParents(room.BuildingId, room.FloorId, room.PropertyId, ct);
                if (parentFailure is not null)
                {
                    await tx.RollbackAsync(ct);
                    await Deny(actor, request, parentFailure, ct);
                    throw new ConflictException(
                        ConflictKind.Lifecycle,
                        "An inactive or inconsistent hierarchy prevents Room reactivation.");
                }
            }
            var beforeStatus = room.Status.ToCanonicalValue();
            if (!(command.Activate ? room.Reactivate() : room.Deactivate()))
            {
                await tx.RollbackAsync(ct);
                await Deny(actor, request, AuditReasonCode.InvalidLifecycleTransition, ct);
                throw new ConflictException(ConflictKind.Lifecycle,
                    "Only an available Room can be deactivated and only an inactive Room can be reactivated.");
            }
            db.SetOriginalRoomVersion(room, command.Version);
            changes = [new AuditFieldChange("Reason", null, command.Reason.Trim()),
                new AuditFieldChange("Status", beforeStatus, room.Status.ToCanonicalValue())];
        }

        audit.StageSucceeded(new AuditEventDraft(actor, request.AuditAction, Capabilities.PropertyManage,
            request.AuditResourceType, room.Id, room.PropertyId, null,
            [new AuditFieldChange("Code", room.Code.Value, room.Code.Value), .. changes]));
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            await tx.DisposeAsync();
            var current = await db.Rooms.AsNoTracking()
                .Where(room => room.Id == id)
                .Select(room => (uint?)room.Version)
                .SingleOrDefaultAsync(ct);
            throw new ConflictException(ConflictKind.Concurrency, "The Room changed. Reload it and retry.",
                current?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (classifier.IsSerializationFailure(exception))
        {
            await tx.RollbackAsync(ct);
            throw new ConflictException(
                ConflictKind.Lifecycle,
                "The Room hierarchy changed concurrently. Reload it and retry.");
        }
        return Map(room);
    }

    private async Task<string?> ValidateParents(Guid? buildingId, Guid? floorId, Guid propertyId, CancellationToken ct)
    {
        if (buildingId is Guid bid)
        {
            var building = await db.Buildings.Where(x => x.Id == bid && x.PropertyId == propertyId)
                .Select(x => (PropertyStatus?)x.Status).SingleOrDefaultAsync(ct);
            if (building is null)
                return AuditReasonCode.InvalidAssignment;
            if (building != PropertyStatus.Active)
                return AuditReasonCode.InactiveProperty;
        }
        if (floorId is Guid fid)
        {
            var floor = await db.Floors
                .Where(candidate => candidate.Id == fid
                    && candidate.PropertyId == propertyId
                    && candidate.BuildingId == buildingId)
                .Select(x => (PropertyStatus?)x.Status).SingleOrDefaultAsync(ct);
            if (floor is null)
                return AuditReasonCode.InvalidAssignment;
            if (floor != PropertyStatus.Active)
                return AuditReasonCode.InactiveProperty;
        }
        return null;
    }

    private Task Deny(AuditActorSnapshot actor, IAuditedRequest request, string reason, CancellationToken ct) =>
        audit.WriteDeniedAsync(new AuditEventDraft(actor, request.AuditAction, Capabilities.PropertyManage,
            request.AuditResourceType, request.AuditResourceId, null, null, Array.Empty<AuditFieldChange>(), reason), ct);

    private static (string Type, decimal? Area, long Rent, int Capacity, Guid? Building, Guid? Floor) Snapshot(Room r) =>
        (r.TypeLabel, r.Area, r.CurrentRent.Amount, r.Capacity, r.BuildingId, r.FloorId);

    private static IReadOnlyCollection<AuditFieldChange> Difference(
        (string Type, decimal? Area, long Rent, int Capacity, Guid? Building, Guid? Floor) before, Room after)
    {
        var changes = new List<AuditFieldChange>();
        Add("TypeLabel", before.Type, after.TypeLabel);
        Add(
            "Area",
            before.Area?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            after.Area?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(
            "CurrentRentAmount",
            before.Rent.ToString(System.Globalization.CultureInfo.InvariantCulture),
            after.CurrentRent.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(
            "Capacity",
            before.Capacity.ToString(System.Globalization.CultureInfo.InvariantCulture),
            after.Capacity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("BuildingId", before.Building?.ToString("D"), after.BuildingId?.ToString("D"));
        Add("FloorId", before.Floor?.ToString("D"), after.FloorId?.ToString("D"));
        return changes;
        void Add(string name, string? oldValue, string? newValue)
        {
            if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
                changes.Add(new AuditFieldChange(name, oldValue, newValue));
        }
    }

    internal static RoomDto Map(Room room) => new(room.Id, room.PropertyId, room.BuildingId, room.FloorId,
        room.Code.Value, room.TypeLabel, room.Area, room.CurrentRent.Amount, room.CurrentRent.Currency,
        room.Capacity, room.Status.ToCanonicalValue(), room.Version);
}

public sealed class UpdateRoomCommandHandler(RoomManagementService service) : IRequestHandler<UpdateRoomCommand, RoomDto>
{
    public Task<RoomDto> Handle(UpdateRoomCommand request, CancellationToken ct) => service.Update(request, ct);
}
public sealed class DeactivateRoomCommandHandler(RoomManagementService service) : IRequestHandler<DeactivateRoomCommand, RoomDto>
{
    public Task<RoomDto> Handle(DeactivateRoomCommand request, CancellationToken ct) => service.Lifecycle(request, ct);
}
public sealed class ReactivateRoomCommandHandler(RoomManagementService service) : IRequestHandler<ReactivateRoomCommand, RoomDto>
{
    public Task<RoomDto> Handle(ReactivateRoomCommand request, CancellationToken ct) => service.Lifecycle(request, ct);
}
