using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

/// <summary>
/// Checks an audit read against the <c>audit.read</c> scope the request's authorization resolved,
/// so every page reflects the reader's access at that moment.
/// </summary>
public sealed class AuditReadAccess(ICurrentAccess currentAccess, IAccessReader access)
{
    public async Task<Result<AuditReaderSession>> AuthorizeAsync(
        Guid? propertyId,
        CancellationToken cancellationToken
    )
    {
        var scope = currentAccess.Scope;
        if (!scope.HasGlobalAccess && scope.PropertyIds.Count == 0)
        {
            return Result<AuditReaderSession>.Failure(ApplicationErrors.Forbidden());
        }

        if (
            propertyId.HasValue
            && !scope.HasGlobalAccess
            && !scope.PropertyIds.Contains(propertyId.Value)
        )
        {
            return Result<AuditReaderSession>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Property, propertyId.Value)
            );
        }

        // An Owner's explicit Property must still exist.
        if (propertyId.HasValue && scope.HasGlobalAccess)
        {
            var exists = await access.GetPropertyAccessAsync(
                currentAccess.UserId,
                propertyId.Value,
                cancellationToken
            );
            if (exists.IsFailure)
            {
                return Result<AuditReaderSession>.Failure(exists.Error);
            }
        }

        return Result<AuditReaderSession>.Success(new(currentAccess.UserId, scope));
    }
}

/// <summary>The reader and the Properties <c>audit.read</c> reaches, with the role at each.</summary>
public sealed record AuditReaderSession(Guid ReaderId, PropertyScope Scope)
{
    /// <summary>
    /// Property names: <c>property.read</c> is held wherever <c>audit.read</c> is.
    /// </summary>
    public PropertyScope PropertyNames => Scope;

    /// <summary>User and Role names: account and access administration is the Owner's.</summary>
    public PropertyScope AccessNames =>
        Scope.HasGlobalAccess ? Scope : new PropertyScope(false, new HashSet<Guid>());
}
