using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Assignments;

/// <summary>What a Contract uses for one service in a month, and why.</summary>
public sealed record ResolvedServiceDto(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Category,
    string Source,
    bool Applies,
    Guid? SeriesId,
    string? SeriesName,
    string? Timing,
    PolicyVersionDto? Version
);

public sealed record ServiceAssignmentDto(
    Guid Id,
    Guid ServiceId,
    string StartMonth,
    string Choice,
    Guid? SeriesId,
    string? SeriesName,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record ContractServicesDto(
    string Month,
    IReadOnlyList<ResolvedServiceDto> Services,
    IReadOnlyList<ServiceAssignmentDto> Assignments
);

/// <summary>
/// Picks the series and version a Contract uses for a service in a month: the latest assignment
/// that has started, else the default series; then the active version of that series with the
/// latest start month not after the month (REQ-SERVICE-003, DEC-088).
/// </summary>
public static class PolicyResolver
{
    /// <summary>The Contract follows the default series, also after choosing "default".</summary>
    public const string SourceDefault = "default";

    /// <summary>The Contract is pinned to a series of its own, or is not charged.</summary>
    public const string SourceAssignment = "assignment";

    /// <summary>The assignment, series and version a Contract uses for a service in a month.</summary>
    public static (
        ContractServiceAssignment? Assignment,
        ServicePolicySeries? Series,
        ServicePolicyVersion? Version
    ) Pick(
        ServiceDefinition service,
        IReadOnlyCollection<ServicePolicySeries> series,
        IReadOnlyCollection<ServicePolicyVersion> versions,
        IReadOnlyCollection<ContractServiceAssignment> assignments,
        DateOnly month
    )
    {
        var assignment = assignments
            .Where(candidate => candidate.ServiceId == service.Id && candidate.StartMonth <= month)
            .OrderByDescending(candidate => candidate.StartMonth)
            .ThenByDescending(candidate => candidate.Created)
            .FirstOrDefault();
        if (assignment?.Choice == AssignmentChoice.NotApplicable)
        {
            return (assignment, null, null);
        }
        var chosen =
            assignment?.Choice == AssignmentChoice.Series
                ? series.SingleOrDefault(candidate => candidate.Id == assignment.SeriesId)
                : series.SingleOrDefault(candidate =>
                    candidate.ServiceId == service.Id && candidate.IsDefault
                );
        var version = chosen is null
            ? null
            : versions
                .Where(candidate =>
                    candidate.SeriesId == chosen.Id
                    && candidate.Status == PolicyVersionStatus.Active
                    && candidate.StartMonth <= month
                )
                .MaxBy(candidate => candidate.StartMonth);
        return (assignment, chosen, version);
    }

    public static ResolvedServiceDto Resolve(
        ServiceDefinition service,
        IReadOnlyCollection<ServicePolicySeries> series,
        IReadOnlyCollection<ServicePolicyVersion> versions,
        IReadOnlyCollection<ContractServiceAssignment> assignments,
        DateOnly month
    )
    {
        var (assignment, chosen, version) = Pick(service, series, versions, assignments, month);
        var notApplicable = assignment?.Choice == AssignmentChoice.NotApplicable;
        return new(
            service.Id,
            service.Code.Value,
            service.Name,
            service.Category.ToCanonicalValue(),
            assignment is null or { Choice: AssignmentChoice.Default }
                ? SourceDefault
                : SourceAssignment,
            !notApplicable && version?.Method != CalculationMethod.NotApplicable,
            chosen?.Id,
            chosen?.Name,
            chosen?.Timing.ToCanonicalValue(),
            version?.ToDto()
        );
    }
}
