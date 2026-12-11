using System.Linq.Expressions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Reports.Common;

/// <summary>The Properties a report request selects; empty or absent means every one in reach.</summary>
public interface IReportSelection
{
    IReadOnlyList<Guid>? PropertyIds { get; }
}

public static class ReportLimits
{
    public const int MaxSelectedProperties = 50;
}

/// <summary>A page of a report drilldown, with the snapshot time and the Properties it read.</summary>
public sealed record ReportPage<T>(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    bool OutOfDate = false
);

public abstract record ReportPagedQuery<TItem>
    : IRequest<Result<ReportPage<TItem>>>,
        IPagedRequest,
        IReportSelection
{
    public IReadOnlyList<Guid>? PropertyIds { get; init; }

    public int Page { get; init; } = PaginationDefaults.Page;

    public int PageSize { get; init; } = PaginationDefaults.PageSize;
}

internal sealed class ReportSelectionValidator<T> : AbstractValidator<T>
    where T : IReportSelection
{
    public ReportSelectionValidator()
    {
        RuleFor(request => request.PropertyIds)
            .Must(ids => ids is null || ids.All(id => id != Guid.Empty))
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(request => request.PropertyIds)
            .Must(ids =>
                ids is null || ids.Distinct().Count() <= ReportLimits.MaxSelectedProperties
            )
            .WithMessage(_ =>
                MessageText.Format(
                    CommonMessages.InclusiveRange,
                    0,
                    ReportLimits.MaxSelectedProperties
                )
            );
    }
}

internal sealed record ReportProperty(Guid Id, string Code, string Name);

/// <summary>
/// What a drilldown knows once its snapshot is open: the business date of that snapshot and the
/// Properties it reads, which are loaded once so a row query neither joins them nor sorts on
/// their code text. <see cref="Order"/> lists the ids by Property code; sorting rows by
/// <c>Array.IndexOf(frame.Order, row.PropertyId)</c> gives that order with an integer key.
/// </summary>
internal sealed class ReportFrame(DateOnly today, IReadOnlyList<ReportProperty> properties)
{
    private readonly Dictionary<Guid, ReportProperty> _byId = properties.ToDictionary(item =>
        item.Id
    );

    public DateOnly Today { get; } = today;

    public Guid[] Order { get; } = [.. properties.Select(item => item.Id)];

    public ReportProperty Property(Guid id) => _byId[id];
}

internal static class ReportPaging
{
    /// <summary>A drilldown whose rows and shape do not depend on the snapshot's business date.</summary>
    internal static Task<Result<ReportPage<TItem>>> ReadAsync<TSource, TRow, TItem>(
        IApplicationDbContext context,
        TimeProvider timeProvider,
        ICurrentAccess access,
        ReportPagedQuery<TItem> request,
        Func<ReportScope, IOrderedQueryable<TSource>> rows,
        Expression<Func<TSource, TRow>> project,
        Func<TRow, TItem> shape,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(
            context,
            timeProvider,
            access,
            request,
            (scope, _) => rows(scope),
            project,
            (row, _) => shape(row),
            withProperties: false,
            cancellationToken
        );

    /// <summary>
    /// A drilldown that sorts and labels its rows by the frame's Properties and business date.
    /// </summary>
    internal static Task<Result<ReportPage<TItem>>> ReadAsync<TSource, TRow, TItem>(
        IApplicationDbContext context,
        TimeProvider timeProvider,
        ICurrentAccess access,
        ReportPagedQuery<TItem> request,
        Func<ReportScope, ReportFrame, IOrderedQueryable<TSource>> rows,
        Expression<Func<TSource, TRow>> project,
        Func<TRow, ReportFrame, TItem> shape,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(
            context,
            timeProvider,
            access,
            request,
            rows,
            project,
            shape,
            withProperties: true,
            cancellationToken
        );

    /// <summary>
    /// Runs one drilldown page inside a read snapshot, so its rows and total agree. Scope is
    /// applied by <paramref name="rows"/> before any filter, count or paging.
    /// </summary>
    internal static async Task<Result<ReportPage<TItem>>> ReadAsync<TSource, TRow, TItem>(
        IApplicationDbContext context,
        TimeProvider timeProvider,
        ICurrentAccess access,
        ReportPagedQuery<TItem> request,
        Func<ReportScope, ReportFrame, IOrderedQueryable<TSource>> rows,
        Expression<Func<TSource, TRow>> project,
        Func<TRow, ReportFrame, TItem> shape,
        bool withProperties,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<ReportPage<TItem>>.Failure(ApplicationErrors.Forbidden());
        }
        var scope = ReportScope.Resolve(request.PropertyIds, access.Scope);
        if (scope.IsEmpty)
        {
            return Result<ReportPage<TItem>>.Success(
                new(timeProvider.GetUtcNow(), [], [], 0, request.Page, request.PageSize)
            );
        }
        await using var read = await ReportReadScope.BeginAsync(
            context,
            timeProvider,
            cancellationToken
        );
        var properties = withProperties
            ? await scope
                .Apply(context.Properties.AsNoTracking(), property => property.Id)
                .OrderBy(property => property.Code.NormalizedValue)
                .ThenBy(property => property.Id)
                .Select(property => new ReportProperty(
                    property.Id,
                    property.Code.Value,
                    property.Name
                ))
                .ToListAsync(cancellationToken)
            : [];
        var frame = new ReportFrame(BusinessCalendar.Today(read.GeneratedAt), properties);
        var page = await PageAsync(rows(scope, frame), request, project, cancellationToken);
        if (page.IsFailure)
        {
            return Result<ReportPage<TItem>>.Failure(page.Error);
        }
        var value = page.Value;
        return Result<ReportPage<TItem>>.Success(
            new(
                read.GeneratedAt,
                AppliedPropertyIds(scope),
                [.. value.Items.Select(row => shape(row, frame))],
                value.TotalCount,
                value.Page,
                value.PageSize
            )
        );
    }

    /// <summary>
    /// Pages like <c>ToPagedResultAsync</c>, but reads the rows first: a page shorter than the page
    /// size ends the list, so its size gives the total and the count query, which would repeat
    /// the work of the rows, is skipped. Both read the same snapshot, so the total stays exact.
    /// </summary>
    private static async Task<Result<PagedResult<TItem>>> PageAsync<TSource, TItem>(
        IOrderedQueryable<TSource> query,
        IPagedRequest request,
        Expression<Func<TSource, TItem>> project,
        CancellationToken cancellationToken
    )
    {
        var page = new PageRequest(request.Page, request.PageSize);
        var validation = await new PageRequestValidator<PageRequest>().ValidateAsync(
            page,
            cancellationToken
        );
        if (!validation.IsValid)
        {
            return Result<PagedResult<TItem>>.Failure(
                ApplicationErrors.Validation(
                    validation
                        .Errors.GroupBy(failure => failure.PropertyName)
                        .ToDictionary(
                            group => group.Key,
                            group => group.Select(failure => failure.ErrorMessage).ToArray()
                        )
                )
            );
        }
        var offset = checked((int)(((long)page.Page - 1) * page.PageSize));
        var items = await query
            .Skip(offset)
            .Take(page.PageSize)
            .Select(project)
            .ToListAsync(cancellationToken);
        var total =
            items.Count < page.PageSize && (items.Count > 0 || offset == 0)
                ? offset + items.Count
                : await query.CountAsync(cancellationToken);
        return Result<PagedResult<TItem>>.Success(
            new PagedResult<TItem>(items, total, page.Page, page.PageSize)
        );
    }

    /// <summary>
    /// The Properties a request selected or a narrow caller reaches. Global access with no
    /// selection returns none, which means every Property, as the series and breakdown do, so a
    /// page never lists the Properties.
    /// </summary>
    internal static IReadOnlyList<Guid> AppliedPropertyIds(ReportScope scope) =>
        scope.IsGlobal ? [] : [.. scope.PropertyIds.Order()];
}
