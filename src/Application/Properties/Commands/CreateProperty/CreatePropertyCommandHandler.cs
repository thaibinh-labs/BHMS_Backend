using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

public sealed class CreatePropertyCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<CreatePropertyCommand, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        CreatePropertyCommand request,
        CancellationToken cancellationToken
    )
    {
        var property = Property.Create(
            request.Code,
            request.Name,
            request.Address,
            request.Description
        );
        context.Properties.Add(property);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                property.Id,
                property.Id,
                PropertyAuditEvents.Created(
                    property.Code.Value,
                    property.Status.ToCanonicalValue()
                ),
                workflowReference: request.AuditWorkflowReference
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property));
    }
}
