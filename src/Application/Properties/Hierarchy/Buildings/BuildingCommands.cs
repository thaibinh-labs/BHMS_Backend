using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

public sealed record CreateBuildingCommand(
    Guid PropertyId,
    string Code,
    string Name)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.building.create";
    public string AuditResourceType => "Building";
    public Guid? AuditResourceId => null;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class CreateBuildingValidator : AbstractValidator<CreateBuildingCommand>
{
    public CreateBuildingValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(BusinessCode.MaxLength);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

public sealed record UpdateBuildingCommand(
    Guid PropertyId,
    Guid Id,
    string Name,
    uint Version)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => "property.building.update";
    public string AuditResourceType => "Building";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class UpdateBuildingValidator : AbstractValidator<UpdateBuildingCommand>
{
    public UpdateBuildingValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Version).GreaterThan(0u);
    }
}

public sealed record BuildingLifecycleCommand(
    Guid PropertyId,
    Guid Id,
    uint Version,
    string Reason,
    bool Activate)
    : IRequest<HierarchyDto>, IAuditedRequest
{
    public string AuditAction => Activate ? "property.building.reactivate" : "property.building.deactivate";
    public string AuditResourceType => "Building";
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

public sealed class BuildingLifecycleValidator : AbstractValidator<BuildingLifecycleCommand>
{
    public BuildingLifecycleValidator()
    {
        RuleFor(x => x.Version).GreaterThan(0u);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).Must(x => !x.Any(char.IsControl));
    }
}

public sealed class CreateBuildingHandler(HierarchyCommandService service) : IRequestHandler<CreateBuildingCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(CreateBuildingCommand r, CancellationToken c) => service.CreateBuilding(r, c);
}

public sealed class UpdateBuildingHandler(HierarchyCommandService s) : IRequestHandler<UpdateBuildingCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(UpdateBuildingCommand r, CancellationToken c) => s.UpdateBuilding(r, c);
}

public sealed class BuildingLifecycleHandler(HierarchyCommandService s) : IRequestHandler<BuildingLifecycleCommand, HierarchyDto>
{
    public Task<HierarchyDto> Handle(BuildingLifecycleCommand r, CancellationToken c) => s.LifecycleBuilding(r, c);
}
