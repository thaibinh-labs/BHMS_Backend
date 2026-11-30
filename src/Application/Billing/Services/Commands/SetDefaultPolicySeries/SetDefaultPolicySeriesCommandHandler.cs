using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Services.Commands.SetDefaultPolicySeries;

public sealed class SetDefaultPolicySeriesCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<SetDefaultPolicySeriesCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        SetDefaultPolicySeriesCommand request,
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
        if (series.IsDefault)
        {
            audit.Skip();
            return Result<ServiceChangedDto>.Success(
                new(series.Id, series.ServiceId, series.Version)
            );
        }
        var previous = await context.PolicySeries.SingleAsync(
            candidate => candidate.ServiceId == series.ServiceId && candidate.IsDefault,
            cancellationToken
        );
        previous.ClearDefault();
        // The old default steps down before the new one takes its place in the unique index.
        await context.SaveChangesAsync(cancellationToken);
        series.MakeDefault();
        context.SetOriginalVersion(series, request.Version);
        audit.Change([ServiceAuditDefinitions.Series.Change(previous.Name, series.Name)]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(series.Id, series.ServiceId, series.Version));
    }
}
