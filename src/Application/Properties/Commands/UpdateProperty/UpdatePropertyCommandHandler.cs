using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<UpdatePropertyCommand, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        UpdatePropertyCommand request,
        CancellationToken cancellationToken
    )
    {
        var property = await context.Properties.SingleOrDefaultAsync(
            candidate => candidate.Id == request.PropertyId,
            cancellationToken
        );
        if (property is null)
        {
            return Result<PropertyDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Property,
                    request.PropertyId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        // Unchanged input still has to satisfy the expected revision.
        if (property.Version != request.Version)
        {
            return Result<PropertyDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.PropertyConcurrencyConflict
                )
            );
        }

        property.UpdateDetails(request.Name, request.Address, request.Description);
        context.SetOriginalVersion(property, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property));
    }
}
