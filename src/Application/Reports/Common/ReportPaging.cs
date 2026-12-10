using System.Linq.Expressions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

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

internal static class ReportPaging
{
    /// <summary>
    /// Runs one drilldown page inside a read snapshot, so its rows and total agree. Scope is
    /// applied by <paramref name="rows"/> before any filter, count or paging.
    /// </summary>
    internal static async Task<Result<ReportPage<TItem>>> ReadAsync<TSource, TRow, TItem>(
        IApplicationDbContext context,
        TimeProvider timeProvider,
        ICurrentAccess access,
        ReportPagedQuery<TItem> request,
        Func<ReportScope, IOrderedQueryable<TSource>> rows,
        Expression<Func<TSource, TRow>> project,
        Func<TRow, TItem> shape,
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
        var page = await rows(scope).ToPagedResultAsync(request, project, cancellationToken);
        if (page.IsFailure)
        {
            return Result<ReportPage<TItem>>.Failure(page.Error);
        }
        var applied = await AppliedPropertyIdsAsync(context, scope, cancellationToken);
        var value = page.Value;
        return Result<ReportPage<TItem>>.Success(
            new(
                read.GeneratedAt,
                applied,
                [.. value.Items.Select(shape)],
                value.TotalCount,
                value.Page,
                value.PageSize
            )
        );
    }

    /// <summary>The Properties a scope reads; global access with no selection lists them all.</summary>
    internal static async Task<IReadOnlyList<Guid>> AppliedPropertyIdsAsync(
        IApplicationDbContext context,
        ReportScope scope,
        CancellationToken cancellationToken
    ) =>
        scope.IsGlobal
            ? await context
                .Properties.AsNoTracking()
                .OrderBy(property => property.Code.NormalizedValue)
                .Select(property => property.Id)
                .ToListAsync(cancellationToken)
            : [.. scope.PropertyIds.Order()];
}
