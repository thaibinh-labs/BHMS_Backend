using BHMS_Backend.Application.Common.Persistence;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IPropertySequences
{
    /// <summary>
    /// Hands out the next number of a Property's sequence. The counter row stays locked until the
    /// transaction ends, so two callers never share a number and a rollback gives the number back.
    /// It must run inside a transaction.
    /// </summary>
    Task<int> NextAsync(
        PropertySequence sequence,
        Guid propertyId,
        CancellationToken cancellationToken
    );
}
