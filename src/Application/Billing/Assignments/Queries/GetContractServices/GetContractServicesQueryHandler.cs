using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Assignments.Queries.GetContractServices;

public sealed class GetContractServicesQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider
) : IRequestHandler<GetContractServicesQuery, Result<ContractServicesDto>>
{
    public async Task<Result<ContractServicesDto>> Handle(
        GetContractServicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var exists = await context.Contracts.AnyAsync(
            contract =>
                contract.Id == request.ContractId && contract.PropertyId == request.PropertyId,
            cancellationToken
        );
        if (!exists)
        {
            return Result<ContractServicesDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Contract,
                    request.ContractId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var month =
            request.Month is { } text && ServicePolicyVersion.TryParseMonth(text, out var parsed)
                ? parsed
                : new DateOnly(today.Year, today.Month, 1);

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
            .Where(candidate =>
                candidate.PropertyId == request.PropertyId
                && candidate.Status == PolicyVersionStatus.Active
            )
            .ToListAsync(cancellationToken);
        var assignments = await context
            .ContractServiceAssignments.AsNoTracking()
            .Where(assignment => assignment.ContractId == request.ContractId)
            .OrderBy(assignment => assignment.StartMonth)
            .ThenBy(assignment => assignment.Created)
            .ToListAsync(cancellationToken);

        return Result<ContractServicesDto>.Success(
            new ContractServicesDto(
                ServicePolicyVersion.MonthCode(month),
                services
                    .Select(service =>
                        PolicyResolver.Resolve(service, series, versions, assignments, month)
                    )
                    .ToList(),
                assignments
                    .Select(assignment => new ServiceAssignmentDto(
                        assignment.Id,
                        assignment.ServiceId,
                        ServicePolicyVersion.MonthCode(assignment.StartMonth),
                        ContractServiceAssignment.ToCanonicalValue(assignment.Choice),
                        assignment.SeriesId,
                        series
                            .SingleOrDefault(candidate => candidate.Id == assignment.SeriesId)
                            ?.Name,
                        assignment.Reason,
                        assignment.Created
                    ))
                    .ToList()
            )
        );
    }
}
