using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

public sealed record CreateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    string Code,
    string Name)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.floor.create";
    public string AuditResourceType => "Floor";
    public Guid? AuditResourceId => null;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class CreateFloorValidator : AbstractValidator<CreateFloorCommand>
{
    public CreateFloorValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(BusinessCode.MaxLength);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

public sealed record UpdateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    Guid Id,
    string Name,
    uint Version)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.floor.update";
    public string AuditResourceType => "Floor";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class UpdateFloorValidator : AbstractValidator<UpdateFloorCommand>
{
    public UpdateFloorValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Version).GreaterThan(0u);
    }
}

public sealed record FloorLifecycleCommand(
    Guid PropertyId,
    Guid BuildingId,
    Guid Id,
    uint Version,
    string Reason,
    bool Activate)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => Activate ? "property.floor.reactivate" : "property.floor.deactivate";
    public string AuditResourceType => "Floor";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class FloorLifecycleValidator : AbstractValidator<FloorLifecycleCommand>
{
    public FloorLifecycleValidator()
    {
        RuleFor(x => x.Version).GreaterThan(0u);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).Must(x => !x.Any(char.IsControl));
    }
}

public sealed class CreateFloorHandler(HierarchyCommandService service) : IRequestHandler<CreateFloorCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(CreateFloorCommand r, CancellationToken c) => service.CreateFloor(r, c);
}

public sealed class UpdateFloorHandler(HierarchyCommandService s) : IRequestHandler<UpdateFloorCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(UpdateFloorCommand r, CancellationToken c) => s.UpdateFloor(r, c);
}

public sealed class FloorLifecycleHandler(HierarchyCommandService s) : IRequestHandler<FloorLifecycleCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(FloorLifecycleCommand r, CancellationToken c) => s.LifecycleFloor(r, c);
}
