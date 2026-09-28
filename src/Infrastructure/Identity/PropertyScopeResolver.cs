using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class PropertyScopeResolver(ApplicationDbContext context, IDatabaseExceptionClassifier classifier) : IPropertyScopeResolver
{
    public async Task<PropertyScope> ResolveAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        try
        {
            await LockActiveScopesForTransactionAsync(userId, cancellationToken);
            var user = await context.Users.AsNoTracking()
                .Where(candidate => candidate.Id == userId && candidate.IsActive)
                .Select(candidate => candidate.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (user == Guid.Empty)
            {
                return new PropertyScope(false, new HashSet<Guid>());
            }

            var isGlobal = await (
                from assignment in context.UserRoles
                join role in context.Roles on assignment.RoleId equals role.Id
                where assignment.UserId == userId && assignment.IsActive && role.IsActive
                    && role.IsDefault && role.IsProtected && role.Name == Roles.Owner
                select role.Id).AnyAsync(cancellationToken);
            if (isGlobal)
            {
                return new PropertyScope(true, new HashSet<Guid>());
            }

            var propertyIds = await context.UserPropertyScopes.AsNoTracking()
                .Where(scope => scope.UserId == userId && scope.IsActive)
                .Select(scope => scope.PropertyId)
                .ToHashSetAsync(cancellationToken);
            return new PropertyScope(false, propertyIds);
        }
        catch (Exception exception) when (classifier.IsSerializationFailure(exception))
        {
            throw new ConflictException(ConflictKind.Concurrency,
                "The Property scope changed while the request was being authorized. Reload and retry.");
        }
    }

    private async Task LockActiveScopesForTransactionAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var transaction = context.Database.CurrentTransaction;
        if (transaction is null)
        {
            return;
        }

        // Hold the exact authority rows shared until the caller commits. A concurrent scope
        // revocation must serialize before or after this operation, never race its commit.
        var connection = context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText =
            "SELECT \"PropertyId\" FROM \"UserPropertyScopes\" WHERE \"UserId\" = @userId AND \"IsActive\" FOR SHARE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "userId";
        parameter.Value = userId;
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        // Read every matching row so the transaction holds every active-scope lock.
        while (await reader.ReadAsync(cancellationToken))
        {
        }
    }
}
