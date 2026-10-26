using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditReadAccess(IAccessService access, IUser user)
{
    public async Task<Result<AuditReaderSession>> AuthorizeAsync(
        Guid? propertyId,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } readerId)
        {
            return Result<AuditReaderSession>.Failure(ApplicationErrors.Unauthenticated());
        }

        var version = await access.GetAccessVersionAsync(readerId, cancellationToken);
        var scope = await access.GetPropertyScopeAsync(
            readerId,
            Capabilities.AuditRead,
            cancellationToken
        );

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

        // Global readers must also resolve an explicitly requested Property authoritatively.
        if (propertyId.HasValue && scope.HasGlobalAccess)
        {
            var accessOutcome = await access.GetPropertyAccessAsync(
                readerId,
                propertyId.Value,
                cancellationToken
            );
            if (accessOutcome.IsFailure)
            {
                return Result<AuditReaderSession>.Failure(accessOutcome.Error);
            }
        }

        return Result<AuditReaderSession>.Success(new(readerId, version, scope));
    }

    public async Task<Result> EnsureUnchangedAsync(
        Guid readerId,
        Guid version,
        CancellationToken cancellationToken
    )
    {
        if (await access.GetAccessVersionAsync(readerId, cancellationToken) != version)
        {
            return Result.Failure(ApplicationErrors.Forbidden());
        }
        return Result.Success();
    }
}

public sealed record AuditReaderSession(Guid ReaderId, Guid Version, PropertyScope Scope);
