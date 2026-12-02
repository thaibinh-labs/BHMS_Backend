using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Periods.Commands.OpenBillingPeriod;

public sealed class OpenBillingPeriodCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<OpenBillingPeriodCommand, Result<BillingPeriodDto>>
{
    public async Task<Result<BillingPeriodDto>> Handle(
        OpenBillingPeriodCommand request,
        CancellationToken cancellationToken
    )
    {
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var latest = await context
            .BillingPeriods.Where(period => period.PropertyId == request.PropertyId)
            .OrderByDescending(period => period.StartDate)
            .FirstOrDefaultAsync(cancellationToken);
        BillingPeriod opened;
        if (latest is null)
        {
            if (request.StartDate is not { } start)
            {
                return Result<BillingPeriodDto>.Failure(BillingPeriodErrors.StartRequired());
            }
            if (start > today)
            {
                return Result<BillingPeriodDto>.Failure(BillingPeriodErrors.NotStarted(start));
            }
            opened = BillingPeriod.OpenFirst(request.PropertyId, start, today);
        }
        else
        {
            var next = latest.EndDate.AddDays(1);
            if (request.StartDate is { } start && start != next)
            {
                return Result<BillingPeriodDto>.Failure(BillingPeriodErrors.StartNotAllowed());
            }
            if (next > today)
            {
                return Result<BillingPeriodDto>.Failure(BillingPeriodErrors.NotStarted(next));
            }
            opened = latest.OpenNext(today);
        }

        context.BillingPeriods.Add(opened);
        audit.Resource(opened.Id);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<BillingPeriodDto>.Success(opened.ToDto());
    }
}
