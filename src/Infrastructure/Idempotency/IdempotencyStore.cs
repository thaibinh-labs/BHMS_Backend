using System.Security.Cryptography;
using System.Text;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Infrastructure.Idempotency;

public sealed class IdempotencyCompletedException()
    : InvalidOperationException("The idempotency key was completed by another request.");

/// <summary>
/// Registers Idempotency-Key identities and completes them inside the business transaction, so one key
/// and intent can commit at most once.
/// </summary>
public sealed class IdempotencyStore(
    ApplicationDbContext context,
    IOptions<IdempotencyOptions> options,
    TimeProvider clock
) : IMutationCommitHook
{
    public const int IntentVersion = 1;
    public static readonly TimeSpan ReceiptLifetime = TimeSpan.FromDays(30);

    private Guid? _armed;

    public string DigestKeyId => options.Value.DigestKeyId;

    public static byte[] KeyDigest(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    public byte[] IntentDigest(string canonicalIntent)
    {
        if (!IdempotencyOptions.TryGetKey(options.Value, out var key))
        {
            throw new InvalidOperationException("The idempotency digest key is not configured.");
        }
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(canonicalIntent));
    }

    public Task<IdempotencyRecord?> FindAsync(
        Guid actorId,
        byte[] keyDigest,
        CancellationToken cancellationToken
    ) =>
        context
            .IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(
                record => record.ActorId == actorId && record.KeyDigest == keyDigest,
                cancellationToken
            );

    public async Task<IdempotencyRecord> RegisterAsync(
        Guid actorId,
        byte[] keyDigest,
        byte[] intentDigest,
        CancellationToken cancellationToken
    )
    {
        var now = clock.GetUtcNow();
        // Expired receipts lose their response; the identity itself is never deleted.
        await context
            .IdempotencyRecords.Where(record =>
                record.ReceiptExpiresAt <= now && record.ResponseBody != null
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(record => record.ResponseBody, (string?)null)
                        .SetProperty(record => record.ResponseLocation, (string?)null),
                cancellationToken
            );
        var id = Guid.CreateVersion7();
        var digestKeyId = DigestKeyId;
        // Raw SQL so concurrent first requests share one row and EF never tracks it.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "IdempotencyRecords"
                ("Id", "ActorId", "KeyDigest", "IntentDigest", "DigestKeyId", "IntentVersion", "RegisteredAt")
            VALUES ({id}, {actorId}, {keyDigest}, {intentDigest}, {digestKeyId}, {IntentVersion}, {now})
            ON CONFLICT ("ActorId", "KeyDigest") DO NOTHING
            """,
            cancellationToken
        );
        return await FindAsync(actorId, keyDigest, cancellationToken)
            ?? throw new InvalidOperationException("The idempotency identity was not registered.");
    }

    /// <summary>Makes the mutation in this request scope complete the identity.</summary>
    public void Arm(Guid recordId) => _armed = recordId;

    public async Task BeforeCommitAsync(CancellationToken cancellationToken)
    {
        if (_armed is not { } recordId)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var completed = await context
            .IdempotencyRecords.Where(record => record.Id == recordId && record.CompletedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(record => record.CompletedAt, now),
                cancellationToken
            );
        if (completed == 0)
        {
            throw new IdempotencyCompletedException();
        }
    }

    public Task SaveReceiptAsync(
        IdempotencyRecord record,
        int status,
        string? location,
        string body,
        CancellationToken cancellationToken
    )
    {
        var expiresAt = record.CompletedAt!.Value + ReceiptLifetime;
        return context
            .IdempotencyRecords.Where(candidate => candidate.Id == record.Id)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(candidate => candidate.ResponseStatus, status)
                        .SetProperty(candidate => candidate.ResponseLocation, location)
                        .SetProperty(candidate => candidate.ResponseBody, body)
                        .SetProperty(candidate => candidate.ReceiptExpiresAt, expiresAt),
                cancellationToken
            );
    }
}
