using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Readings.Queries.SearchMeterReadings;

public sealed class SearchMeterReadingsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<SearchMeterReadingsQuery, Result<PagedResult<MeterReadingRowDto>>>
{
    public async Task<Result<PagedResult<MeterReadingRowDto>>> Handle(
        SearchMeterReadingsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Scope first: only readings of this Property's Meters are counted and paged.
        var rows =
            from reading in context.MeterReadings.AsNoTracking()
            join meter in context.Meters.AsNoTracking() on reading.MeterId equals meter.Id
            where meter.PropertyId == request.PropertyId
            select new { Reading = reading, MeterCode = meter.Code };
        if (request.MeterId is { } meterId)
        {
            rows = rows.Where(row => row.Reading.MeterId == meterId);
        }
        if (request.BillingPeriodId is { } periodId)
        {
            rows = rows.Where(row => row.Reading.BillingPeriodId == periodId);
        }
        if (request.Context is { } contextValue)
        {
            var readingContext = MeterValueExtensions.ParseContext(contextValue);
            rows = rows.Where(row => row.Reading.Context == readingContext);
        }
        if (request.Status is { } statusValue)
        {
            var status = MeterValueExtensions.ParseReadingStatus(statusValue);
            rows = rows.Where(row => row.Reading.Status == status);
        }
        return await rows.OrderByDescending(row => row.Reading.ReadingDate)
            .ThenByDescending(row => row.Reading.Value)
            .ThenByDescending(row => row.Reading.Created)
            .ThenBy(row => row.Reading.Id)
            .ToPagedResultAsync(
                request,
                row => new MeterReadingRowDto(
                    row.Reading.Id,
                    row.Reading.MeterId,
                    row.MeterCode.Value,
                    row.Reading.Context.ToCanonicalValue(),
                    row.Reading.ReadingDate,
                    row.Reading.Value,
                    row.Reading.Status.ToCanonicalValue(),
                    row.Reading.BillingPeriodId,
                    row.Reading.Reason,
                    row.Reading.SupersededById,
                    row.Reading.Created
                ),
                cancellationToken
            );
    }
}
