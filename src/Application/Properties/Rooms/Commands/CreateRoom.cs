using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

[Authorize(Capabilities.PropertyManage)]
public sealed record CreateRoomCommand(Guid PropertyId, Guid? BuildingId, Guid? FloorId, string Code,
    string TypeLabel, decimal? Area, long CurrentRentAmount, string Currency, int Capacity, string Status)
    : IRequest<RoomDto>, IAuditedRequest
{
    public string AuditAction => "property.room.create";
    public string AuditResourceType => "Room";
    public Guid? AuditResourceId { get; set; }
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed record RoomDto(Guid Id, Guid PropertyId, Guid? BuildingId, Guid? FloorId, string Code,
    string TypeLabel, decimal? Area, long CurrentRentAmount, string Currency, int Capacity, string Status, uint Version);

public sealed class CreateRoomCommandValidator : AbstractValidator<CreateRoomCommand>
{
    public CreateRoomCommandValidator()
    {
        RuleFor(x => x.PropertyId).NotEmpty().OverridePropertyName("propertyId");

        RuleFor(x => x.Code).Cascade(CascadeMode.Stop).Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Code is required.").Must(x => x.Trim().Length <= BusinessCode.MaxLength)
            .WithMessage($"Code must not exceed {BusinessCode.MaxLength} characters.")
            .Must(x => !x.Any(char.IsControl))
            .WithMessage("Code cannot contain control characters.")
            .OverridePropertyName("code");

        RuleFor(x => x.TypeLabel).Cascade(CascadeMode.Stop).Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Type label is required.").Must(x => x.Trim().Length <= Room.TypeLabelMaxLength)
            .WithMessage($"Type label must not exceed {Room.TypeLabelMaxLength} characters.")
            .Must(x => !x.Any(char.IsControl))
            .WithMessage("Type label cannot contain control characters.")
            .OverridePropertyName("typeLabel");

        RuleFor(x => x.FloorId)
            .Must((command, floorId) => !floorId.HasValue || command.BuildingId.HasValue)
            .WithMessage("A Floor requires a Building.").OverridePropertyName("floorId");

        RuleFor(x => x.Area)
            .Must(x => !x.HasValue
                || (x.Value > 0
                    && x.Value <= 99_999_999.99m
                    && decimal.Round(x.Value, 2) == x.Value))
            .WithMessage("Area must be greater than zero and fit decimal(10,2).").OverridePropertyName("area");

        RuleFor(x => x.CurrentRentAmount).GreaterThanOrEqualTo(0).OverridePropertyName("currentRentAmount");

        RuleFor(x => x.Currency).Must(x => string.Equals(x?.Trim(), "VND", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Only VND is supported.").OverridePropertyName("currency");

        RuleFor(x => x.Capacity).GreaterThanOrEqualTo(Room.CapacityMinimum).OverridePropertyName("capacity");

        RuleFor(x => x.Status).Must(x => x is "available" or "inactive")
            .WithMessage("A new Room must be available or inactive.").OverridePropertyName("status");
    }
}

public sealed class CreateRoomCommandHandler(IApplicationDbContext db, IUser user, IAccessService access,
    IPropertyScopeResolver scopeResolver, IDatabaseExceptionClassifier classifier, IAuditService audit)
    : IRequestHandler<CreateRoomCommand, RoomDto>
{
    public async Task<RoomDto> Handle(CreateRoomCommand request, CancellationToken cancellationToken)
    {
        var userId = user.Id ?? throw new UnauthorizedAccessException();
        await using var tx = await db.BeginSerializableTransactionAsync(cancellationToken);
        var actor = await access.GetAccessSnapshotAsync(userId, cancellationToken);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
        {
            await tx.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.MissingCapability, cancellationToken);
            throw new ForbiddenAccessException();
        }

        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        if (!scope.HasGlobalAccess && !scope.PropertyIds.Contains(request.PropertyId))
        {
            await tx.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Property", request.PropertyId.ToString("D"));
        }

        var property = await db.Properties.SingleOrDefaultAsync(x => x.Id == request.PropertyId, cancellationToken);
        if (property is null)
        {
            await tx.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Property", request.PropertyId.ToString("D"));
        }
        if (property.Status != PropertyStatus.Active)
        {
            await tx.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.InactiveProperty, cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "An inactive Property prevents Room creation.");
        }

        if (request.BuildingId is Guid buildingId)
        {
            var building = await db.Buildings.SingleOrDefaultAsync(
                candidate => candidate.Id == buildingId
                    && candidate.PropertyId == request.PropertyId,
                cancellationToken);
            if (building is null)
            {
                await tx.RollbackAsync(cancellationToken);
                await DenyAsync(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
                throw new NotFoundException("Building", buildingId.ToString("D"));
            }
            if (building.Status != PropertyStatus.Active)
            {
                await tx.RollbackAsync(cancellationToken);
                await DenyAsync(actor, request, AuditReasonCode.InactiveProperty, cancellationToken);
                throw new ConflictException(ConflictKind.Lifecycle, "An inactive Building prevents Room creation.");
            }
        }

        if (request.FloorId is Guid floorId)
        {
            var floor = await db.Floors.SingleOrDefaultAsync(
                candidate => candidate.Id == floorId
                    && candidate.PropertyId == request.PropertyId
                    && candidate.BuildingId == request.BuildingId,
                cancellationToken);
            if (floor is null)
            {
                await tx.RollbackAsync(cancellationToken);
                await DenyAsync(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
                throw new NotFoundException("Floor", floorId.ToString("D"));
            }
            if (floor.Status != PropertyStatus.Active)
            {
                await tx.RollbackAsync(cancellationToken);
                await DenyAsync(actor, request, AuditReasonCode.InactiveProperty, cancellationToken);
                throw new ConflictException(ConflictKind.Lifecycle, "An inactive Floor prevents Room creation.");
            }
        }

        var status = RoomStatusExtensions.FromCanonicalValue(request.Status);
        var room = Room.Create(request.PropertyId, request.Code, request.TypeLabel, request.Area,
            request.CurrentRentAmount, request.Capacity, request.BuildingId, request.FloorId,
            request.Currency, status);

        request.AuditResourceId = room.Id;

        db.Rooms.Add(room);

        audit.StageSucceeded(new AuditEventDraft(actor, request.AuditAction, Capabilities.PropertyManage,
            request.AuditResourceType, room.Id, room.PropertyId, null,
            [new("Code", null, room.Code.Value), new("TypeLabel", null, room.TypeLabel),
             new("Area", null, room.Area?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
             new("CurrentRentAmount", null, room.CurrentRent.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
             new("Capacity", null, room.Capacity.ToString(System.Globalization.CultureInfo.InvariantCulture)),
             new("Status", null, room.Status.ToCanonicalValue())]));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (classifier.IsUniqueConstraintViolation(
            exception,
            DatabaseConstraintNames.RoomNormalizedCodeUnique))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Duplicate, "A Room with this code already exists in the Property.");
        }
        catch (Exception exception) when (classifier.IsSerializationFailure(exception))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(
                ConflictKind.Lifecycle,
                "The Property hierarchy changed during Room creation. Reload it and retry.");
        }

        return Map(room);
    }

    private Task DenyAsync(
        AuditActorSnapshot actor,
        CreateRoomCommand request,
        string reason,
        CancellationToken cancellationToken) =>
        audit.WriteDeniedAsync(
            new AuditEventDraft(
                actor,
                request.AuditAction,
                Capabilities.PropertyManage,
                request.AuditResourceType,
                request.AuditResourceId,
                request.PropertyId,
                null,
                Array.Empty<AuditFieldChange>(),
                reason),
            cancellationToken);

    private static RoomDto Map(Room room) => new(room.Id, room.PropertyId, room.BuildingId, room.FloorId,
        room.Code.Value, room.TypeLabel, room.Area, room.CurrentRent.Amount, room.CurrentRent.Currency,
        room.Capacity, room.Status.ToCanonicalValue(), room.Version);
}
