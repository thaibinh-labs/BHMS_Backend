using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IUserAccountStore
{
    Task LockAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken);

    Task<UserAccountSnapshot?> GetAsync(Guid userId, CancellationToken cancellationToken);

    // Participates in the existing transaction; never commits independently.
    Task<Result> UpdateAsync(
        UserAccountSnapshot account,
        Guid expectedVersion,
        CancellationToken cancellationToken
    );

    void ClearTracking();
}
