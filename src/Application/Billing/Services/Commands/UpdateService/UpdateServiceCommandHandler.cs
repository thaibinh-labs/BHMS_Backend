using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdateService;

public sealed class UpdateServiceCommandHandler(IApplicationDbContext context, IAuditScope audit)
    : IRequestHandler<UpdateServiceCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        UpdateServiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Services.FindServiceAsync(
            request.PropertyId,
            request.ServiceId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<ServiceChangedDto>.Failure(loaded.Error);
        }
        var service = loaded.Value;
        if (service.Version != request.Version)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Concurrency());
        }
        service.Rename(request.Name);
        if (audit.Changed(service).Count == 0)
        {
            audit.Skip();
            return Result<ServiceChangedDto>.Success(new(service.Id, service.Id, service.Version));
        }
        context.SetOriginalVersion(service, request.Version);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(service.Id, service.Id, service.Version));
    }
}
