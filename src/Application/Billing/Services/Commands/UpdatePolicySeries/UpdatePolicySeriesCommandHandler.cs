using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicySeries;

public sealed class UpdatePolicySeriesCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<UpdatePolicySeriesCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        UpdatePolicySeriesCommand request,
        CancellationToken cancellationToken
    )
    {
        var found = await context.PolicySeries.FindSeriesAsync(
            request.PropertyId,
            request.ServiceId,
            request.SeriesId,
            cancellationToken
        );
        if (found.IsFailure)
        {
            return Result<ServiceChangedDto>.Failure(found.Error);
        }
        var series = found.Value;
        if (series.Version != request.Version)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Concurrency());
        }
        var before = series.Name;
        series.Rename(request.Name);
        if (before == series.Name)
        {
            audit.Skip();
            return Result<ServiceChangedDto>.Success(
                new(series.Id, series.ServiceId, series.Version)
            );
        }
        audit.Change([ServiceAuditDefinitions.Series.Change(before, series.Name)]);
        context.SetOriginalVersion(series, request.Version);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(series.Id, series.ServiceId, series.Version));
    }
}
