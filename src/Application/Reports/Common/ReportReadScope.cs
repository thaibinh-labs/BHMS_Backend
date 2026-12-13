using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.Reports.Common;

/// <summary>
/// One read-only snapshot for every query of a report request, so a summary and the figures
/// beside it describe the same data. Disposing ends the snapshot; nothing is committed.
/// </summary>
public sealed class ReportReadScope : IAsyncDisposable
{
    private readonly IApplicationTransaction _transaction;

    private ReportReadScope(IApplicationTransaction transaction, DateTimeOffset generatedAt)
    {
        _transaction = transaction;
        GeneratedAt = generatedAt;
    }

    public DateTimeOffset GeneratedAt { get; }

    public static async Task<ReportReadScope> BeginAsync(
        IApplicationDbContext context,
        TimeProvider timeProvider,
        CancellationToken cancellationToken
    ) => new(await context.BeginReadSnapshotAsync(cancellationToken), timeProvider.GetUtcNow());

    public ValueTask DisposeAsync() => _transaction.DisposeAsync();
}
