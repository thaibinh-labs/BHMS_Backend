using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Queries.ListServices;

public sealed class ListServicesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ListServicesQuery, Result<IReadOnlyList<ServiceDto>>>
{
    public async Task<Result<IReadOnlyList<ServiceDto>>> Handle(
        ListServicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var services = await context
            .Services.AsNoTracking()
            .Where(service => service.PropertyId == request.PropertyId)
            .OrderBy(service => service.NormalizedCode)
            .ToListAsync(cancellationToken);
        var series = await context
            .PolicySeries.AsNoTracking()
            .Where(candidate => candidate.PropertyId == request.PropertyId)
            .ToListAsync(cancellationToken);
        var versions = await context
            .PolicyVersions.AsNoTracking()
            .Where(candidate => candidate.PropertyId == request.PropertyId)
            .ToListAsync(cancellationToken);

        return Result<IReadOnlyList<ServiceDto>>.Success(
            services
                .Select(service => new ServiceDto(
                    service.Id,
                    service.Code.Value,
                    service.Name,
                    service.Category.ToCanonicalValue(),
                    service.Version,
                    series
                        .Where(candidate => candidate.ServiceId == service.Id)
                        .OrderByDescending(candidate => candidate.IsDefault)
                        .ThenBy(candidate => candidate.Name)
                        .Select(candidate => new PolicySeriesDto(
                            candidate.Id,
                            candidate.Name,
                            candidate.Timing.ToCanonicalValue(),
                            candidate.IsDefault,
                            candidate.Version,
                            versions
                                .Where(version => version.SeriesId == candidate.Id)
                                .OrderByDescending(version => version.StartMonth)
                                .ThenBy(version => version.Status)
                                .Select(version => version.ToDto())
                                .ToList()
                        ))
                        .ToList()
                ))
                .ToList()
        );
    }
}
