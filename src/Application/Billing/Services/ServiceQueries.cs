using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services;

internal static class ServiceQueries
{
    internal static async Task<Result<ServiceDefinition>> FindServiceAsync(
        this IQueryable<ServiceDefinition> services,
        Guid propertyId,
        Guid serviceId,
        CancellationToken cancellationToken
    ) =>
        await services.SingleOrDefaultAsync(
            service => service.Id == serviceId && service.PropertyId == propertyId,
            cancellationToken
        )
            is { } service
            ? Result<ServiceDefinition>.Success(service)
            : Result<ServiceDefinition>.Failure(
                ServiceErrors.NotFound(ResourceNames.Service, serviceId)
            );

    internal static async Task<Result<ServicePolicySeries>> FindSeriesAsync(
        this IQueryable<ServicePolicySeries> series,
        Guid propertyId,
        Guid serviceId,
        Guid seriesId,
        CancellationToken cancellationToken
    ) =>
        await series.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == seriesId
                && candidate.ServiceId == serviceId
                && candidate.PropertyId == propertyId,
            cancellationToken
        )
            is { } found
            ? Result<ServicePolicySeries>.Success(found)
            : Result<ServicePolicySeries>.Failure(
                ServiceErrors.NotFound(ResourceNames.ServicePolicySeries, seriesId)
            );

    /// <summary>Another active version of the series already starts in the month.</summary>
    internal static Task<bool> StartTakenAsync(
        this IQueryable<ServicePolicyVersion> versions,
        Guid seriesId,
        DateOnly startMonth,
        Guid? except,
        CancellationToken cancellationToken
    ) =>
        versions.AnyAsync(
            version =>
                version.SeriesId == seriesId
                && version.StartMonth == startMonth
                && version.Status == PolicyVersionStatus.Active
                && version.Id != except,
            cancellationToken
        );

    internal static PolicyVersionDto ToDto(this ServicePolicyVersion version) =>
        new(
            version.Id,
            ServicePolicyVersion.MonthCode(version.StartMonth),
            version.Method.ToCanonicalValue(),
            version.UnitPrice,
            version.FixedAmount,
            version.Note,
            version.Status.ToCanonicalValue(),
            version.Version
        );
}
