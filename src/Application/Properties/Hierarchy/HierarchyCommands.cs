using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

internal interface IHierarchyMutation : IAuditedRequest
{
    Guid PropertyId { get; }
    uint Version { get; }
    string Name { get; }
    string Code { get; }
    string Reason { get; }
    bool Activate { get; }
}

[Authorize(Capabilities.PropertyManage)]
public sealed class HierarchyCommandService(
    IApplicationDbContext db,
    IUser user,
    IAccessService access,
    IPropertyScopeResolver scopes,
    IDatabaseExceptionClassifier classifier,
    IAuditService audit)
{
    public async Task<HierarchyDto> CreateBuilding(CreateBuildingCommand request, CancellationToken cancellationToken) =>
        await Create(request, request.PropertyId, null, cancellationToken);
    public async Task<HierarchyDto> CreateFloor(CreateFloorCommand request, CancellationToken cancellationToken) =>
        await Create(request, request.PropertyId, request.BuildingId, cancellationToken);

    public async Task<HierarchyDto> UpdateBuilding(UpdateBuildingCommand request, CancellationToken cancellationToken)
    {
        var actor = await Authorize(request, request.PropertyId, cancellationToken);
        var entity = await db.Buildings.SingleOrDefaultAsync(
            building => building.Id == request.Id
                && building.PropertyId == request.PropertyId,
            cancellationToken);
        if (entity is null)
            throw new NotFoundException("Building", request.Id.ToString("D"));
        var before = entity.Name;
        entity.UpdateDetails(request.Name);
        db.SetOriginalBuildingVersion(entity, request.Version);
        IReadOnlyCollection<AuditFieldChange> changes = before == entity.Name
            ? []
            : [new AuditFieldChange("Name", before, entity.Name)];
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyManage,
            request.AuditResourceType,
            request.Id,
            request.PropertyId,
            null,
            changes));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(ConflictKind.Concurrency, "The Building changed. Reload it and retry.");
        }
        return Map(entity);
    }
    public async Task<HierarchyDto> UpdateFloor(UpdateFloorCommand request, CancellationToken cancellationToken)
    {
        var actor = await Authorize(request, request.PropertyId, cancellationToken);
        var entity = await db.Floors.SingleOrDefaultAsync(
            floor => floor.Id == request.Id
                && floor.PropertyId == request.PropertyId
                && floor.BuildingId == request.BuildingId,
            cancellationToken);
        if (entity is null)
            throw new NotFoundException("Floor", request.Id.ToString("D"));
        var before = entity.Name;
        entity.UpdateDetails(request.Name);
        db.SetOriginalFloorVersion(entity, request.Version);
        IReadOnlyCollection<AuditFieldChange> changes = before == entity.Name
            ? []
            : [new AuditFieldChange("Name", before, entity.Name)];
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyManage,
            request.AuditResourceType,
            request.Id,
            request.PropertyId,
            null,
            changes));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(ConflictKind.Concurrency, "The Floor changed. Reload it and retry.");
        }
        return Map(entity);
    }
    public async Task<HierarchyDto> LifecycleBuilding(BuildingLifecycleCommand request, CancellationToken cancellationToken)
    {
        var actor = await Authorize(request, request.PropertyId, cancellationToken);
        await using var tx = await db.BeginSerializableTransactionAsync(cancellationToken);
        var entity = await db.Buildings.SingleOrDefaultAsync(
            building => building.Id == request.Id
                && building.PropertyId == request.PropertyId,
            cancellationToken);
        if (entity is null)
        {
            await tx.RollbackAsync(cancellationToken);
            throw new NotFoundException("Building", request.Id.ToString("D"));
        }
        if (!request.Activate && await db.Floors.AnyAsync(
            floor => floor.BuildingId == request.Id
                && floor.Status == PropertyStatus.Active,
            cancellationToken))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "A Building with active Floors cannot be deactivated.");
        }
        if (request.Activate && !await db.Properties.AnyAsync(
            property => property.Id == request.PropertyId
                && property.Status == PropertyStatus.Active,
            cancellationToken))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "An inactive Property prevents reactivation.");
        }
        if (!(request.Activate ? entity.Reactivate() : entity.Deactivate()))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "The Building is already in the requested state.");
        }
        db.SetOriginalBuildingVersion(entity, request.Version);
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyManage,
            request.AuditResourceType,
            request.Id,
            request.PropertyId,
            null,
            [
                new AuditFieldChange("Reason", null, request.Reason.Trim()),
                new AuditFieldChange(
                    "Status",
                    request.Activate ? "inactive" : "active",
                    entity.Status.ToCanonicalValue())
            ]));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Concurrency, "The Building changed. Reload it and retry.");
        }
        return Map(entity);
    }
    public async Task<HierarchyDto> LifecycleFloor(FloorLifecycleCommand request, CancellationToken cancellationToken)
    {
        var actor = await Authorize(request, request.PropertyId, cancellationToken);
        await using var tx = await db.BeginSerializableTransactionAsync(cancellationToken);
        var entity = await db.Floors.SingleOrDefaultAsync(
            floor => floor.Id == request.Id
                && floor.PropertyId == request.PropertyId
                && floor.BuildingId == request.BuildingId,
            cancellationToken);
        if (entity is null)
        {
            await tx.RollbackAsync(cancellationToken);
            throw new NotFoundException("Floor", request.Id.ToString("D"));
        }
        if (request.Activate && !await db.Buildings.AnyAsync(
            building => building.Id == request.BuildingId
                && building.PropertyId == request.PropertyId
                && building.Status == PropertyStatus.Active,
            cancellationToken))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "An inactive Building prevents reactivation.");
        }
        if (!(request.Activate ? entity.Reactivate() : entity.Deactivate()))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle, "The Floor is already in the requested state.");
        }
        db.SetOriginalFloorVersion(entity, request.Version);
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyManage,
            request.AuditResourceType,
            request.Id,
            request.PropertyId,
            null,
            [
                new AuditFieldChange("Reason", null, request.Reason.Trim()),
                new AuditFieldChange(
                    "Status",
                    request.Activate ? "inactive" : "active",
                    entity.Status.ToCanonicalValue())
            ]));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Concurrency, "The Floor changed. Reload it and retry.");
        }
        return Map(entity);
    }

    public async Task<HierarchyDto> GetBuilding(Guid propertyId, Guid id, CancellationToken cancellationToken)
    {
        await Authorize(new HierarchyAccessRequest(propertyId), propertyId, cancellationToken);
        var building = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.PropertyId == propertyId && candidate.Id == id,
            cancellationToken);
        return building is null
            ? throw new NotFoundException("Building", id.ToString("D"))
            : Map(building);
    }
    public async Task<IReadOnlyList<HierarchyDto>> ListBuildings(Guid propertyId, CancellationToken cancellationToken)
    {
        await Authorize(new HierarchyAccessRequest(propertyId), propertyId, cancellationToken);
        var rows = await db.Buildings.AsNoTracking().Where(x => x.PropertyId == propertyId).ToListAsync(cancellationToken);
        return rows.OrderBy(x => x.Code.NormalizedValue, StringComparer.Ordinal).Select(Map).ToArray();
    }
    public async Task<HierarchyDto> GetFloor(Guid propertyId, Guid buildingId, Guid id, CancellationToken cancellationToken)
    {
        await Authorize(new HierarchyAccessRequest(propertyId), propertyId, cancellationToken);
        var x = await db.Floors.AsNoTracking().SingleOrDefaultAsync(
            floor => floor.PropertyId == propertyId
                && floor.BuildingId == buildingId
                && floor.Id == id,
            cancellationToken);
        return x is null ? throw new NotFoundException("Floor", id.ToString("D")) : Map(x);
    }
    public async Task<IReadOnlyList<HierarchyDto>> ListFloors(
        Guid propertyId,
        Guid buildingId,
        CancellationToken cancellationToken)
    {
        await Authorize(new HierarchyAccessRequest(propertyId), propertyId, cancellationToken);
        var rows = await db.Floors.AsNoTracking()
            .Where(floor => floor.PropertyId == propertyId && floor.BuildingId == buildingId)
            .ToListAsync(cancellationToken);
        return rows.OrderBy(x => x.Code.NormalizedValue, StringComparer.Ordinal).Select(Map).ToArray();
    }
    public async Task<HierarchyDto> Create(
        IAuditedRequest request,
        Guid propertyId,
        Guid? buildingId,
        CancellationToken cancellationToken)
    {
        var actor = await Authorize(request, propertyId, cancellationToken);
        await using var tx = await db.BeginSerializableTransactionAsync(cancellationToken);
        var property = await db.Properties.SingleOrDefaultAsync(
            candidate => candidate.Id == propertyId
                && candidate.Status == PropertyStatus.Active,
            cancellationToken);
        if (property is null)
        {
            await tx.RollbackAsync(cancellationToken);
            await Deny(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Property", propertyId.ToString("D"));
        }
        if (buildingId is null)
        {
            var cmd = (CreateBuildingCommand)request;
            var entity = Building.Create(propertyId, cmd.Code, cmd.Name);
            db.Buildings.Add(entity);
            audit.StageSucceeded(new AuditEventDraft(
                actor,
                request.AuditAction,
                Capabilities.PropertyManage,
                request.AuditResourceType,
                entity.Id,
                propertyId,
                null,
                [
                    new AuditFieldChange("Code", null, entity.Code.Value),
                    new AuditFieldChange("Name", null, entity.Name)
                ]));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (classifier.IsUniqueConstraintViolation(
                exception,
                DatabaseConstraintNames.BuildingNormalizedCodeUnique))
            {
                await tx.RollbackAsync(cancellationToken);
                throw new ConflictException(ConflictKind.Duplicate, "A Building with this code already exists in the Property.");
            }
            return Map(entity);
        }
        var parent = await db.Buildings.SingleOrDefaultAsync(
            building => building.Id == buildingId
                && building.PropertyId == propertyId
                && building.Status == PropertyStatus.Active,
            cancellationToken);
        if (parent is null)
        {
            await tx.RollbackAsync(cancellationToken);
            await Deny(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Building", buildingId.Value.ToString("D"));
        }
        var floorCmd = (CreateFloorCommand)request;
        var floor = Floor.Create(propertyId, buildingId.Value, floorCmd.Code, floorCmd.Name);
        db.Floors.Add(floor);
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyManage,
            request.AuditResourceType,
            floor.Id,
            propertyId,
            null,
            [
                new AuditFieldChange("Code", null, floor.Code.Value),
                new AuditFieldChange("Name", null, floor.Name)
            ]));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception e) when (classifier.IsUniqueConstraintViolation(e, DatabaseConstraintNames.FloorNormalizedCodeUnique))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new ConflictException(ConflictKind.Duplicate, "A Floor with this code already exists in the Building.");
        }
        return Map(floor);
    }
    private async Task<AuditActorSnapshot> Authorize(
        IAuditedRequest request,
        Guid propertyId,
        CancellationToken cancellationToken)
    {
        var id = user.Id ?? throw new UnauthorizedAccessException();
        var actor = await access.GetAccessSnapshotAsync(id, cancellationToken);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
        {
            await Deny(actor, request, AuditReasonCode.MissingCapability, cancellationToken);
            throw new ForbiddenAccessException();
        }
        var scope = await scopes.ResolveAsync(id, cancellationToken);
        if (!scope.HasGlobalAccess && !scope.PropertyIds.Contains(propertyId))
        {
            await Deny(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Property", propertyId.ToString("D"));
        }
        return actor;
    }
    private Task Deny(AuditActorSnapshot actor, IAuditedRequest request, string reason, CancellationToken cancellationToken) =>
        audit.WriteDeniedAsync(
            new(actor, request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType,
                request.AuditResourceId, request.AuditPropertyId, null, Array.Empty<AuditFieldChange>(), reason),
            cancellationToken);
    private static HierarchyDto Map(Building building) => new(
        building.Id,
        building.PropertyId,
        null,
        building.Code.Value,
        building.Name,
        building.Status.ToCanonicalValue(),
        building.Version);

    private static HierarchyDto Map(Floor floor) => new(
        floor.Id,
        floor.PropertyId,
        floor.BuildingId,
        floor.Code.Value,
        floor.Name,
        floor.Status.ToCanonicalValue(),
        floor.Version);
}

public sealed record HierarchyAccessRequest(Guid PropertyId) : IAuditedRequest
{
    public string AuditAction => "property.hierarchy.read";
    public string AuditResourceType => "Property";
    public Guid? AuditResourceId => PropertyId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}
