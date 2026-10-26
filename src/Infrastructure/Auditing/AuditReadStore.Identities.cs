using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed partial class AuditReadStore
{
    public async Task<AuditIdentityResult> ReadCurrentIdentitiesAsync(
        AuditIdentityBatch batch,
        CancellationToken cancellationToken
    )
    {
        var properties = new Dictionary<Guid, AuditCurrentIdentityDto>();
        var resources = new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>();
        var propertyIds = batch
            .PropertyIds.Concat(
                batch
                    .Targets.Where(key =>
                        key.ResourceType == AuditResourceType.Property
                        && key.PropertyId == key.ResourceId
                    )
                    .Select(key => key.ResourceId)
            )
            .Distinct()
            .ToArray();
        if (propertyIds.Length > 0)
        {
            var rows = await context
                .Properties.AsNoTracking()
                .Where(value => propertyIds.Contains(value.Id))
                .Select(value => new
                {
                    value.Id,
                    Code = value.Code.Value,
                    value.Name,
                })
                .ToArrayAsync(cancellationToken);
            foreach (var row in rows)
            {
                var identity = Identity(row.Code, row.Name);
                if (identity is null)
                {
                    continue;
                }
                if (batch.PropertyIds.Contains(row.Id))
                {
                    properties[row.Id] = identity;
                }
                var key = new AuditIdentityKey(AuditResourceType.Property, row.Id, row.Id);
                if (batch.Targets.Contains(key))
                {
                    resources[key] = identity;
                }
            }
        }

        foreach (
            var type in new[]
            {
                AuditResourceType.Building,
                AuditResourceType.Floor,
                AuditResourceType.Room,
            }
        )
        {
            var keys = batch
                .Targets.Where(key => key.ResourceType == type && key.PropertyId.HasValue)
                .ToArray();
            if (keys.Length == 0)
            {
                continue;
            }
            var ids = keys.Select(key => key.ResourceId).Distinct().ToArray();
            var scopeIds = keys.Select(key => key.PropertyId!.Value).Distinct().ToArray();
            IQueryable<IdentityRow> query = type switch
            {
                AuditResourceType.Building => context
                    .Buildings.AsNoTracking()
                    .Where(value => ids.Contains(value.Id) && scopeIds.Contains(value.PropertyId))
                    .Select(value => new IdentityRow(
                        value.Id,
                        value.PropertyId,
                        value.Code.Value,
                        value.Name
                    )),
                AuditResourceType.Floor => context
                    .Floors.AsNoTracking()
                    .Where(value => ids.Contains(value.Id) && scopeIds.Contains(value.PropertyId))
                    .Select(value => new IdentityRow(
                        value.Id,
                        value.PropertyId,
                        value.Code.Value,
                        value.Name
                    )),
                _ => context
                    .Rooms.AsNoTracking()
                    .Where(value => ids.Contains(value.Id) && scopeIds.Contains(value.PropertyId))
                    .Select(value => new IdentityRow(
                        value.Id,
                        value.PropertyId,
                        value.Code.Value,
                        null
                    )),
            };
            Add(type, await query.ToArrayAsync(cancellationToken));
        }

        var userKeys = batch
            .Targets.Where(key => key.ResourceType == AuditResourceType.User)
            .ToArray();
        if (userKeys.Length > 0)
        {
            var globalIds = userKeys
                .Where(key => key.PropertyId is null)
                .Select(key => key.ResourceId)
                .ToArray();
            var localIds = userKeys
                .Where(key => key.PropertyId.HasValue)
                .Select(key => key.ResourceId)
                .Distinct()
                .ToArray();
            var scopeIds = userKeys
                .Where(key => key.PropertyId.HasValue)
                .Select(key => key.PropertyId!.Value)
                .Distinct()
                .ToArray();
            var global = context
                .Users.AsNoTracking()
                .Where(user => globalIds.Contains(user.Id))
                .Select(user => new
                {
                    user.Id,
                    PropertyId = (Guid?)null,
                    Name = user.DisplayName,
                });
            var local =
                from membership in context.UserPropertyScopes.AsNoTracking()
                join user in context.Users.AsNoTracking() on membership.UserId equals user.Id
                where
                    membership.IsActive
                    && localIds.Contains(user.Id)
                    && scopeIds.Contains(membership.PropertyId)
                select new
                {
                    user.Id,
                    PropertyId = (Guid?)membership.PropertyId,
                    Name = user.DisplayName,
                };
            Add(
                AuditResourceType.User,
                await global
                    .Concat(local)
                    .Select(row => new IdentityRow(row.Id, row.PropertyId, null, row.Name))
                    .ToArrayAsync(cancellationToken)
            );
        }

        var roleKeys = batch
            .Targets.Where(key => key.ResourceType == AuditResourceType.Role)
            .ToArray();
        if (roleKeys.Length > 0)
        {
            var globalIds = roleKeys
                .Where(key => key.PropertyId is null)
                .Select(key => key.ResourceId)
                .ToArray();
            var localIds = roleKeys
                .Where(key => key.PropertyId.HasValue)
                .Select(key => key.ResourceId)
                .Distinct()
                .ToArray();
            var scopeIds = roleKeys
                .Where(key => key.PropertyId.HasValue)
                .Select(key => key.PropertyId!.Value)
                .Distinct()
                .ToArray();
            var global = context
                .Roles.AsNoTracking()
                .Where(role =>
                    globalIds.Contains(role.Id) && role.IsDefault && role.PropertyId == null
                )
                .Select(role => new
                {
                    role.Id,
                    PropertyId = (Guid?)null,
                    Name = role.DisplayName ?? role.Name,
                });
            var local =
                from property in context.Properties.AsNoTracking()
                from role in context.Roles.AsNoTracking()
                where
                    scopeIds.Contains(property.Id)
                    && localIds.Contains(role.Id)
                    && !role.IsProtected
                    && (role.IsDefault && role.PropertyId == null || role.PropertyId == property.Id)
                select new
                {
                    role.Id,
                    PropertyId = (Guid?)property.Id,
                    Name = role.DisplayName ?? role.Name,
                };
            Add(
                AuditResourceType.Role,
                await global
                    .Concat(local)
                    .Select(row => new IdentityRow(row.Id, row.PropertyId, null, row.Name))
                    .ToArrayAsync(cancellationToken)
            );
        }

        return new(properties, resources);

        void Add(string type, IEnumerable<IdentityRow> rows)
        {
            foreach (var row in rows)
            {
                var key = new AuditIdentityKey(type, row.Id, row.PropertyId);
                if (batch.Targets.Contains(key) && Identity(row.Code, row.Name) is { } identity)
                {
                    resources[key] = identity;
                }
            }
        }
    }

    private static AuditCurrentIdentityDto? Identity(string? code, string? name)
    {
        code = string.IsNullOrWhiteSpace(code) ? null : code;
        name = string.IsNullOrWhiteSpace(name) ? null : name;
        return code is null && name is null ? null : new(code, name);
    }

    private sealed record IdentityRow(Guid Id, Guid? PropertyId, string? Code, string? Name);
}
