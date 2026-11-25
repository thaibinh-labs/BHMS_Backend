using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Data;

internal sealed class PropertySequences(ApplicationDbContext context) : IPropertySequences
{
    public async Task<int> NextAsync(
        PropertySequence sequence,
        Guid propertyId,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentException.ThrowIfNullOrWhiteSpace(sequence.Resource);
        if (sequence.Resource.Length > PropertySequenceCounter.ResourceMaxLength)
        {
            throw new ArgumentException("The resource name is too long.", nameof(sequence));
        }
        if (context.Database.CurrentTransaction is null)
        {
            // Outside a transaction the number would survive a rollback and the lock would end at once.
            throw new InvalidOperationException("A sequence number needs an open transaction.");
        }

        // One atomic upsert: the first call inserts 1, later calls add 1, and the row lock holds
        // until commit. Interpolation turns the values into parameters.
        var next = await context
            .Database.SqlQuery<int>(
                $"""
                INSERT INTO "PropertySequences" ("PropertyId", "Resource", "LastSequence")
                VALUES ({propertyId}, {sequence.Resource}, 1)
                ON CONFLICT ("PropertyId", "Resource") DO UPDATE
                SET "LastSequence" = "PropertySequences"."LastSequence" + 1
                RETURNING "LastSequence" AS "Value"
                """
            )
            .ToListAsync(cancellationToken);
        return next.Single();
    }
}
