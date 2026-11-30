using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicySeries;

public sealed class CreatePolicySeriesCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<CreatePolicySeriesCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        CreatePolicySeriesCommand request,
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
        ServiceValues.TryParseTiming(request.Timing, out var timing);
        var series = ServicePolicySeries.Create(service, request.Name, timing);
        context.PolicySeries.Add(series);
        audit.Change([ServiceAuditDefinitions.Series.Change(null, series.Name)]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(series.Id, service.Id, series.Version));
    }
}
