using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicyVersion;

public sealed class UpdatePolicyVersionCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<UpdatePolicyVersionCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        UpdatePolicyVersionCommand request,
        CancellationToken cancellationToken
    )
    {
        var version = await context.PolicyVersions.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.VersionId && candidate.PropertyId == request.PropertyId,
            cancellationToken
        );
        var series = version is null
            ? null
            : await context.PolicySeries.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == version.SeriesId && candidate.ServiceId == request.ServiceId,
                cancellationToken
            );
        if (version is null || series is null)
        {
            return Result<ServiceChangedDto>.Failure(
                ServiceErrors.NotFound(ResourceNames.ServicePolicyVersion, request.VersionId)
            );
        }
        if (version.Version != request.Version)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Concurrency());
        }
        if (
            await context.FinalizedCharges.AnyAsync(
                charge => charge.PolicyVersionId == version.Id,
                cancellationToken
            ) || await InvoiceLocks.VersionIssuedAsync(context, version.Id, cancellationToken)
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.VersionUsed());
        }
        if (version.Status == PolicyVersionStatus.Cancelled)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.Lifecycle());
        }
        if (
            version.Status == PolicyVersionStatus.Active
            && string.IsNullOrWhiteSpace(request.Reason)
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.ReasonRequired());
        }
        var service = await context.Services.SingleAsync(
            candidate => candidate.Id == series.ServiceId,
            cancellationToken
        );
        ServicePolicyVersion.TryParseMonth(request.StartMonth, out var month);
        ServiceValues.TryParseMethod(request.Method, out var method);
        var lockedFrom = await context
            .FinalizedCharges.Where(charge =>
                charge.SeriesId == series.Id && charge.PeriodMonth >= month
            )
            .MaxAsync(charge => (DateOnly?)charge.PeriodMonth, cancellationToken);
        var billedFrom = await InvoiceLocks.SeriesLockedFromAsync(
            context,
            series.Id,
            month,
            cancellationToken
        );
        lockedFrom =
            lockedFrom is { } a && billedFrom is { } b ? (a > b ? a : b) : lockedFrom ?? billedFrom;
        if (lockedFrom is { } locked)
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.MonthLocked(locked));
        }
        if (!ServicePolicyVersion.Fits(service.Category, series.Timing, method))
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.MethodNotAllowed());
        }
        if (
            version.Status == PolicyVersionStatus.Active
            && await context.PolicyVersions.StartTakenAsync(
                series.Id,
                month,
                version.Id,
                cancellationToken
            )
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.StartTaken());
        }
        version.Update(
            series,
            service.Category,
            month,
            method,
            request.UnitPrice,
            request.FixedAmount,
            request.Note
        );
        audit.Change(ServiceAuditDefinitions.VersionChanges(series, version, true));
        context.SetOriginalVersion(version, request.Version);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(version.Id, service.Id, version.Version));
    }
}
