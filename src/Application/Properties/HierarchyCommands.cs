using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

public sealed record HierarchyDto(Guid Id, Guid PropertyId, Guid? BuildingId, string Code, string Name, string Status, uint Version);
public sealed record CreateBuildingCommand(Guid PropertyId, string Code, string Name) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.building.create"; public string AuditResourceType => "Building"; public Guid? AuditResourceId => null; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}
public sealed record CreateFloorCommand(Guid PropertyId, Guid BuildingId, string Code, string Name) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.floor.create"; public string AuditResourceType => "Floor"; public Guid? AuditResourceId => null; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}
public sealed record UpdateBuildingCommand(Guid PropertyId, Guid Id, string Name, uint Version) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.building.update"; public string AuditResourceType => "Building"; public Guid? AuditResourceId => Id; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}
public sealed record UpdateFloorCommand(Guid PropertyId, Guid BuildingId, Guid Id, string Name, uint Version) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.floor.update"; public string AuditResourceType => "Floor"; public Guid? AuditResourceId => Id; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}
public sealed record BuildingLifecycleCommand(Guid PropertyId, Guid Id, uint Version, string Reason, bool Activate) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => Activate ? "property.building.reactivate" : "property.building.deactivate"; public string AuditResourceType => "Building"; public Guid? AuditResourceId => Id; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}
public sealed record FloorLifecycleCommand(Guid PropertyId, Guid BuildingId, Guid Id, uint Version, string Reason, bool Activate) : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => Activate ? "property.floor.reactivate" : "property.floor.deactivate"; public string AuditResourceType => "Floor"; public Guid? AuditResourceId => Id; public Guid? AuditPropertyId => PropertyId; public string? AuditWorkflowReference => null;
}

public sealed class CreateBuildingValidator : AbstractValidator<CreateBuildingCommand>
{
    public CreateBuildingValidator() { RuleFor(x=>x.Code).NotEmpty().MaximumLength(BusinessCode.MaxLength); RuleFor(x=>x.Name).NotEmpty().MaximumLength(200); }
}
public sealed class CreateFloorValidator : AbstractValidator<CreateFloorCommand>
{
    public CreateFloorValidator() { RuleFor(x=>x.Code).NotEmpty().MaximumLength(BusinessCode.MaxLength); RuleFor(x=>x.Name).NotEmpty().MaximumLength(200); }
}
public sealed class UpdateBuildingValidator : AbstractValidator<UpdateBuildingCommand>
{
    public UpdateBuildingValidator() { RuleFor(x=>x.Name).NotEmpty().MaximumLength(200); RuleFor(x=>x.Version).GreaterThan(0u); }
}
public sealed class UpdateFloorValidator : AbstractValidator<UpdateFloorCommand>
{
    public UpdateFloorValidator() { RuleFor(x=>x.Name).NotEmpty().MaximumLength(200); RuleFor(x=>x.Version).GreaterThan(0u); }
}
public sealed class BuildingLifecycleValidator : AbstractValidator<BuildingLifecycleCommand>
{
    public BuildingLifecycleValidator() { RuleFor(x=>x.Version).GreaterThan(0u); RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500).Must(x=>!x.Any(char.IsControl)); }
}
public sealed class FloorLifecycleValidator : AbstractValidator<FloorLifecycleCommand>
{
    public FloorLifecycleValidator() { RuleFor(x=>x.Version).GreaterThan(0u); RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500).Must(x=>!x.Any(char.IsControl)); }
}

internal interface IHierarchyMutation : IAuditedRequest { Guid PropertyId { get; } uint Version { get; } string Name { get; } string Code { get; } string Reason { get; } bool Activate { get; } }

[Authorize(Capabilities.PropertyManage)]
public sealed class HierarchyCommandService(IApplicationDbContext db, IUser user, IAccessService access, IPropertyScopeResolver scopes,
    IDatabaseExceptionClassifier classifier, IAuditService audit)
{
    public async Task<HierarchyDto> CreateBuilding(CreateBuildingCommand request, CancellationToken ct) =>
        await Create(request, request.PropertyId, null, ct);
    public async Task<HierarchyDto> CreateFloor(CreateFloorCommand request, CancellationToken ct) =>
        await Create(request, request.PropertyId, request.BuildingId, ct);

    public async Task<HierarchyDto> UpdateBuilding(UpdateBuildingCommand r, CancellationToken ct)
    {
        var actor = await Authorize(r, r.PropertyId, ct);
        var entity = await db.Buildings.SingleOrDefaultAsync(x => x.Id == r.Id && x.PropertyId == r.PropertyId, ct);
        if (entity is null) throw new NotFoundException("Building", r.Id.ToString("D"));
        var before = entity.Name; entity.UpdateDetails(r.Name); db.SetOriginalBuildingVersion(entity, r.Version);
        audit.StageSucceeded(new(actor, r.AuditAction, Capabilities.PropertyManage, r.AuditResourceType, r.Id, r.PropertyId, null, before == entity.Name ? [] : [new("Name", before, entity.Name)]));
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { throw new ConflictException(ConflictKind.Concurrency, "The Building changed. Reload it and retry."); }
        return Map(entity);
    }
    public async Task<HierarchyDto> UpdateFloor(UpdateFloorCommand r, CancellationToken ct)
    {
        var actor = await Authorize(r, r.PropertyId, ct);
        var entity = await db.Floors.SingleOrDefaultAsync(x => x.Id == r.Id && x.PropertyId == r.PropertyId && x.BuildingId == r.BuildingId, ct);
        if (entity is null) throw new NotFoundException("Floor", r.Id.ToString("D"));
        var before = entity.Name; entity.UpdateDetails(r.Name); db.SetOriginalFloorVersion(entity, r.Version);
        audit.StageSucceeded(new(actor, r.AuditAction, Capabilities.PropertyManage, r.AuditResourceType, r.Id, r.PropertyId, null, before == entity.Name ? [] : [new("Name", before, entity.Name)]));
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { throw new ConflictException(ConflictKind.Concurrency, "The Floor changed. Reload it and retry."); }
        return Map(entity);
    }
    public async Task<HierarchyDto> LifecycleBuilding(BuildingLifecycleCommand r, CancellationToken ct)
    {
        var actor = await Authorize(r, r.PropertyId, ct);
        await using var tx = await db.BeginSerializableTransactionAsync(ct);
        var entity = await db.Buildings.SingleOrDefaultAsync(x => x.Id == r.Id && x.PropertyId == r.PropertyId, ct);
        if (entity is null) { await tx.RollbackAsync(ct); throw new NotFoundException("Building", r.Id.ToString("D")); }
        if (!r.Activate && await db.Floors.AnyAsync(x => x.BuildingId == r.Id && x.Status == PropertyStatus.Active, ct)) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Lifecycle, "A Building with active Floors cannot be deactivated."); }
        if (r.Activate && !await db.Properties.AnyAsync(x => x.Id == r.PropertyId && x.Status == PropertyStatus.Active, ct)) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Lifecycle, "An inactive Property prevents reactivation."); }
        if (!(r.Activate ? entity.Reactivate() : entity.Deactivate())) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Lifecycle, "The Building is already in the requested state."); }
        db.SetOriginalBuildingVersion(entity, r.Version); audit.StageSucceeded(new(actor,r.AuditAction,Capabilities.PropertyManage,r.AuditResourceType,r.Id,r.PropertyId,null,[new("Reason",null,r.Reason.Trim()),new("Status",r.Activate?"inactive":"active",entity.Status.ToCanonicalValue())]));
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Concurrency,"The Building changed. Reload it and retry."); }
        return Map(entity);
    }
    public async Task<HierarchyDto> LifecycleFloor(FloorLifecycleCommand r, CancellationToken ct)
    {
        var actor = await Authorize(r, r.PropertyId, ct);
        await using var tx = await db.BeginSerializableTransactionAsync(ct);
        var entity = await db.Floors.SingleOrDefaultAsync(x => x.Id == r.Id && x.PropertyId == r.PropertyId && x.BuildingId == r.BuildingId, ct);
        if (entity is null) { await tx.RollbackAsync(ct); throw new NotFoundException("Floor", r.Id.ToString("D")); }
        if (r.Activate && !await db.Buildings.AnyAsync(x => x.Id == r.BuildingId && x.PropertyId == r.PropertyId && x.Status == PropertyStatus.Active, ct)) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Lifecycle, "An inactive Building prevents reactivation."); }
        if (!(r.Activate ? entity.Reactivate() : entity.Deactivate())) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Lifecycle,"The Floor is already in the requested state."); }
        db.SetOriginalFloorVersion(entity, r.Version); audit.StageSucceeded(new(actor,r.AuditAction,Capabilities.PropertyManage,r.AuditResourceType,r.Id,r.PropertyId,null,[new("Reason",null,r.Reason.Trim()),new("Status",r.Activate?"inactive":"active",entity.Status.ToCanonicalValue())]));
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Concurrency,"The Floor changed. Reload it and retry."); }
        return Map(entity);
    }

    public async Task<HierarchyDto> GetBuilding(Guid propertyId, Guid id, CancellationToken ct)
    { await Authorize(new HierarchyAccessRequest(propertyId), propertyId, ct); var x = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(v => v.PropertyId == propertyId && v.Id == id, ct); return x is null ? throw new NotFoundException("Building", id.ToString("D")) : Map(x); }
    public async Task<IReadOnlyList<HierarchyDto>> ListBuildings(Guid propertyId, CancellationToken ct)
    { await Authorize(new HierarchyAccessRequest(propertyId), propertyId, ct); var rows = await db.Buildings.AsNoTracking().Where(x => x.PropertyId == propertyId).ToListAsync(ct); return rows.OrderBy(x => x.Code.NormalizedValue, StringComparer.Ordinal).Select(Map).ToArray(); }
    public async Task<HierarchyDto> GetFloor(Guid propertyId, Guid buildingId, Guid id, CancellationToken ct)
    { await Authorize(new HierarchyAccessRequest(propertyId), propertyId, ct); var x = await db.Floors.AsNoTracking().SingleOrDefaultAsync(v => v.PropertyId == propertyId && v.BuildingId == buildingId && v.Id == id, ct); return x is null ? throw new NotFoundException("Floor", id.ToString("D")) : Map(x); }
    public async Task<IReadOnlyList<HierarchyDto>> ListFloors(Guid propertyId, Guid buildingId, CancellationToken ct)
    { await Authorize(new HierarchyAccessRequest(propertyId), propertyId, ct); var rows = await db.Floors.AsNoTracking().Where(x => x.PropertyId == propertyId && x.BuildingId == buildingId).ToListAsync(ct); return rows.OrderBy(x => x.Code.NormalizedValue, StringComparer.Ordinal).Select(Map).ToArray(); }
    public async Task<HierarchyDto> Create(IAuditedRequest request, Guid propertyId, Guid? buildingId, CancellationToken ct)
    {
        var actor = await Authorize(request, propertyId, ct);
        await using var tx = await db.BeginSerializableTransactionAsync(ct);
        var property = await db.Properties.SingleOrDefaultAsync(x => x.Id == propertyId && x.Status == PropertyStatus.Active, ct);
        if (property is null) { await tx.RollbackAsync(ct); await Deny(actor, request, AuditReasonCode.TargetNotFound, ct); throw new NotFoundException("Property", propertyId.ToString("D")); }
        if (buildingId is null)
        {
            var cmd = (CreateBuildingCommand)request;
            var entity = Building.Create(propertyId, cmd.Code, cmd.Name); db.Buildings.Add(entity);
            audit.StageSucceeded(new(actor, request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType, entity.Id, propertyId, null, [new("Code", null, entity.Code.Value), new("Name", null, entity.Name)]));
            try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
            catch (Exception e) when (classifier.IsUniqueConstraintViolation(e, DatabaseConstraintNames.BuildingNormalizedCodeUnique)) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Duplicate, "A Building with this code already exists in the Property."); }
            return Map(entity);
        }
        var parent = await db.Buildings.SingleOrDefaultAsync(x => x.Id == buildingId && x.PropertyId == propertyId && x.Status == PropertyStatus.Active, ct);
        if (parent is null) { await tx.RollbackAsync(ct); await Deny(actor, request, AuditReasonCode.TargetNotFound, ct); throw new NotFoundException("Building", buildingId.Value.ToString("D")); }
        var floorCmd = (CreateFloorCommand)request; var floor = Floor.Create(propertyId, buildingId.Value, floorCmd.Code, floorCmd.Name); db.Floors.Add(floor);
        audit.StageSucceeded(new(actor, request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType, floor.Id, propertyId, null, [new("Code", null, floor.Code.Value), new("Name", null, floor.Name)]));
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (Exception e) when (classifier.IsUniqueConstraintViolation(e, DatabaseConstraintNames.FloorNormalizedCodeUnique)) { await tx.RollbackAsync(ct); throw new ConflictException(ConflictKind.Duplicate, "A Floor with this code already exists in the Building."); }
        return Map(floor);
    }
    private async Task<AuditActorSnapshot> Authorize(IAuditedRequest request, Guid propertyId, CancellationToken ct)
    {
        var id = user.Id ?? throw new UnauthorizedAccessException(); var actor = await access.GetAccessSnapshotAsync(id, ct);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage)) { await Deny(actor, request, AuditReasonCode.MissingCapability, ct); throw new ForbiddenAccessException(); }
        var scope = await scopes.ResolveAsync(id, ct);
        if (!scope.HasGlobalAccess && !scope.PropertyIds.Contains(propertyId)) { await Deny(actor, request, AuditReasonCode.TargetNotFound, ct); throw new NotFoundException("Property", propertyId.ToString("D")); }
        return actor;
    }
    private Task Deny(AuditActorSnapshot actor, IAuditedRequest req, string reason, CancellationToken ct) => audit.WriteDeniedAsync(new(actor, req.AuditAction, Capabilities.PropertyManage, req.AuditResourceType, req.AuditResourceId, req.AuditPropertyId, null, Array.Empty<AuditFieldChange>(), reason), ct);
    private static HierarchyDto Map(Building x) => new(x.Id,x.PropertyId,null,x.Code.Value,x.Name,x.Status.ToCanonicalValue(),x.Version);
    private static HierarchyDto Map(Floor x) => new(x.Id,x.PropertyId,x.BuildingId,x.Code.Value,x.Name,x.Status.ToCanonicalValue(),x.Version);
}

public sealed class CreateBuildingHandler(HierarchyCommandService service) : IRequestHandler<CreateBuildingCommand, HierarchyDto> { public Task<HierarchyDto> Handle(CreateBuildingCommand r,CancellationToken c)=>service.CreateBuilding(r,c); }
public sealed class CreateFloorHandler(HierarchyCommandService service) : IRequestHandler<CreateFloorCommand, HierarchyDto> { public Task<HierarchyDto> Handle(CreateFloorCommand r,CancellationToken c)=>service.CreateFloor(r,c); }
public sealed record HierarchyAccessRequest(Guid PropertyId) : IAuditedRequest { public string AuditAction=>"property.hierarchy.read"; public string AuditResourceType=>"Property"; public Guid? AuditResourceId=>PropertyId; public Guid? AuditPropertyId=>PropertyId; public string? AuditWorkflowReference=>null; }
public sealed class UpdateBuildingHandler(HierarchyCommandService s):IRequestHandler<UpdateBuildingCommand,HierarchyDto>{public Task<HierarchyDto> Handle(UpdateBuildingCommand r,CancellationToken c)=>s.UpdateBuilding(r,c);}
public sealed class UpdateFloorHandler(HierarchyCommandService s):IRequestHandler<UpdateFloorCommand,HierarchyDto>{public Task<HierarchyDto> Handle(UpdateFloorCommand r,CancellationToken c)=>s.UpdateFloor(r,c);}
public sealed class BuildingLifecycleHandler(HierarchyCommandService s):IRequestHandler<BuildingLifecycleCommand,HierarchyDto>{public Task<HierarchyDto> Handle(BuildingLifecycleCommand r,CancellationToken c)=>s.LifecycleBuilding(r,c);}
public sealed class FloorLifecycleHandler(HierarchyCommandService s):IRequestHandler<FloorLifecycleCommand,HierarchyDto>{public Task<HierarchyDto> Handle(FloorLifecycleCommand r,CancellationToken c)=>s.LifecycleFloor(r,c);}
