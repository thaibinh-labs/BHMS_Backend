namespace BHMS_Backend.Application.Common.Persistence;

/// <summary>Runs inside the mutation transaction after business changes are saved.</summary>
public interface IMutationCommitHook
{
    Task BeforeCommitAsync(CancellationToken cancellationToken);
}
