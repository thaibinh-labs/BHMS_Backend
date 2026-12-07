using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicyVersion;

public sealed class CreatePolicyVersionCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<CreatePolicyVersionCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        CreatePolicyVersionCommand request,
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
        var version = ServicePolicyVersion.Create(
            series,
            service.Category,
            month,
            method,
            request.UnitPrice,
            request.FixedAmount,
            request.Note
        );
        context.PolicyVersions.Add(version);
        audit.Change(ServiceAuditDefinitions.VersionChanges(series, version, true));
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(version.Id, service.Id, version.Version));
    }
}
