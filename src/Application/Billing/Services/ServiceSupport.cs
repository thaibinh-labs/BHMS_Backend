using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services;

/// <summary>What a change returns; the client reloads the service list for the rest.</summary>
public sealed record ServiceChangedDto(Guid Id, Guid ServiceId, uint Version);

public sealed record PolicyVersionDto(
    Guid Id,
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount,
    string? Note,
    string Status,
    uint Version
);

public sealed record PolicySeriesDto(
    Guid Id,
    string Name,
    string Timing,
    bool IsDefault,
    uint Version,
    IReadOnlyList<PolicyVersionDto> Versions
);

public sealed record ServiceDto(
    Guid Id,
    string Code,
    string Name,
    string Category,
    uint Version,
    IReadOnlyList<PolicySeriesDto> Series
);

public static class ServiceConstraintNames
{
    public const string CodeUnique = "UX_Services_PropertyId_NormalizedCode";
    public const string UtilityUnique = "UX_Services_PropertyId_Category_Utility";
    public const string DefaultSeriesUnique = "UX_PolicySeries_ServiceId_Default";
    public const string ActiveStartUnique = "UX_PolicyVersions_SeriesId_StartMonth_Active";

    internal static IReadOnlyDictionary<string, Func<ApplicationError>> Errors { get; } =
        new Dictionary<string, Func<ApplicationError>>
        {
            [CodeUnique] = ServiceErrors.DuplicateCode,
            [UtilityUnique] = ServiceErrors.DuplicateUtility,
            [DefaultSeriesUnique] = ServiceErrors.Concurrency,
            [ActiveStartUnique] = ServiceErrors.StartTaken,
        };
}

public static class ServiceFields
{
    public const string Method = "Method";
    public const string StartMonth = "StartMonth";
    public const string Price = "UnitPrice";
    public const string Reason = "Reason";
}

internal static class ServiceErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateServiceCode,
            AuditReasonCode.ServiceDuplicateCode
        );

    internal static ApplicationError DuplicateUtility() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateUtilityService,
            AuditReasonCode.ServiceDuplicateUtility
        );

    internal static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.ServiceConcurrencyConflict);

    internal static ApplicationError Lifecycle() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.ServiceLifecycleConflict,
            AuditReasonCode.ServiceLifecycleConflict
        );

    internal static ApplicationError StartTaken() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.VersionStartTaken,
            AuditReasonCode.ServiceLifecycleConflict
        );

    internal static ApplicationError MethodNotAllowed() =>
        ApplicationErrors.Validation(ServiceFields.Method, BillingMessages.MethodNotAllowed);

    internal static ApplicationError ReasonRequired() =>
        ApplicationErrors.Validation(ServiceFields.Reason, BillingMessages.VersionReasonRequired);

    internal static ApplicationError NotFound(string resource, Guid id) =>
        ApplicationErrors.NotFound(resource, id, AuditReasonCode.TargetNotFound);
}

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
