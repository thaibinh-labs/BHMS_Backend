using System.Collections.Frozen;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Persistence;

/// <summary>
/// A command whose handler runs inside one Serializable transaction that the pipeline opens,
/// saves and commits. The handler only changes tracked entities and stages audit events.
/// </summary>
public interface ITransactionalRequest
{
    /// <summary>Named unique constraints the command may violate, with the duplicate error each means.</summary>
    IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        FrozenDictionary<string, Func<ApplicationError>>.Empty;
}
