namespace BHMS_Backend.Application.Common.Persistence;

/// <summary>
/// Files the current transactional command stops referencing, deleted after a commit, and files it
/// wrote for rows that may not commit, deleted after a rollback. The transaction behaviour deletes
/// them once the outcome is known, best effort.
/// </summary>
public sealed class PendingFileDeletes
{
    private readonly List<string> _afterCommit = [];
    private readonly List<string> _afterRollback = [];

    public void AfterCommit(string key) => _afterCommit.Add(key);

    public void AfterRollback(string key) => _afterRollback.Add(key);

    internal IReadOnlyList<string> For(bool committed) => committed ? _afterCommit : _afterRollback;
}
