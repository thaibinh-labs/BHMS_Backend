using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Infrastructure.Data;

public static class InitialiserExtensions
{
    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var initialiser =
            scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.MigrateAsync();
    }

    public static async Task SeedDatabaseAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var initialiser =
            scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.SeedAsync();
    }
}

public class ApplicationDbContextInitialiser
{
    private readonly ILogger<ApplicationDbContextInitialiser> _logger;

    private readonly ApplicationDbContext _context;

    private readonly RoleManager<ApplicationRole> _roleManager;

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly BootstrapOwnerOptions _bootstrapOwner;

    private readonly IAuditService _auditService;

    public ApplicationDbContextInitialiser(
        ILogger<ApplicationDbContextInitialiser> logger,
        ApplicationDbContext context,
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IOptions<BootstrapOwnerOptions> bootstrapOwner,
        IAuditService auditService
    )
    {
        _logger = logger;
        _context = context;
        _roleManager = roleManager;
        _userManager = userManager;
        _bootstrapOwner = bootstrapOwner.Value;
        _auditService = auditService;
    }

    public async Task MigrateAsync()
    {
        try
        {
            await _context.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "Database migration failed. ExceptionType={ExceptionType}",
                ex.GetType().Name
            );
            throw;
        }
    }

    public async Task SeedAsync()
    {
        try
        {
            await TrySeedAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "Database seeding failed. ExceptionType={ExceptionType}",
                ex.GetType().Name
            );
            throw;
        }
    }

    public async Task TrySeedAsync()
    {
        await UpsertPermissionDefinitionsAsync();

        foreach (var (roleName, baselineCapabilities) in CapabilityCatalog.DefaultRoleMappings)
        {
            var role = await _roleManager.FindByNameAsync(roleName);

            if (role is null)
            {
                role = new ApplicationRole
                {
                    Name = roleName,
                    IsActive = true,
                    IsDefault = true,
                    IsProtected = roleName == Roles.Owner,
                };

                EnsureSucceeded(
                    await _roleManager.CreateAsync(role),
                    $"create default role profile '{roleName}'"
                );
            }
            else
            {
                var shouldBeProtected = roleName == Roles.Owner;

                if (!role.IsDefault || role.IsProtected != shouldBeProtected)
                {
                    role.IsDefault = true;
                    role.IsProtected = shouldBeProtected;
                    EnsureSucceeded(
                        await _roleManager.UpdateAsync(role),
                        $"mark default role profile '{roleName}'"
                    );
                }
            }

            // A capability the role has never had a row for is new to the catalog: grant it.
            // An administrator's removal keeps the row inactive, so it is never re-granted here.
            var known = await _context
                .RolePermissions.Where(mapping => mapping.RoleId == role.Id)
                .Select(mapping => mapping.PermissionKey)
                .ToListAsync();
            _context.RolePermissions.AddRange(
                baselineCapabilities
                    .Except(known, StringComparer.Ordinal)
                    .Select(capability => new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionKey = capability,
                        IsActive = true,
                    })
            );

            if (role.IsProtected && known.Count > 0)
            {
                await EnsureCriticalOwnerMappingsAsync(role.Id);
            }
        }

        await _context.SaveChangesAsync();

        if (!_bootstrapOwner.Enabled)
        {
            return;
        }

        if (await HasActiveOwnerAsync())
        {
            _logger.LogInformation("An active Owner already exists; one-time setup was skipped.");

            return;
        }

        var email = _bootstrapOwner.Email!;

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw new InvalidOperationException(
                "Bootstrap Owner setup cannot use an identifier that already belongs to other account."
            );
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();

        var owner = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = email,
            CreatedAtUtc = TimeProvider.System.GetUtcNow(),
            LastModifiedAtUtc = TimeProvider.System.GetUtcNow(),
            IsActive = true,
        };

        EnsureSucceeded(
            await _userManager.CreateAsync(owner, _bootstrapOwner.Password!),
            "create bootstrap Owner"
        );
        EnsureSucceeded(
            await _userManager.AddToRoleAsync(owner, Roles.Owner),
            "assign the bootstrap Owner role"
        );

        _auditService.StageSucceeded(UserAuditEvents.Bootstrap(owner.Id, Roles.Owner));
        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        _logger.LogInformation(
            "Bootstrap Owner was created. Remove the one-time bootstrap secret configuration."
        );
    }

    private async Task UpsertPermissionDefinitionsAsync()
    {
        var existing = await _context.PermissionDefinitions.ToDictionaryAsync(
            permission => permission.Key,
            StringComparer.Ordinal
        );

        foreach (var definition in CapabilityCatalog.All)
        {
            if (!existing.TryGetValue(definition.Key, out var permission))
            {
                _context.PermissionDefinitions.Add(
                    new PermissionDefinition
                    {
                        Key = definition.Key,
                        Module = definition.Module,
                        Action = definition.Action,
                        Risk = definition.Risk.ToString(),
                        IsActive = true,
                        IsDeprecated = false,
                    }
                );
                continue;
            }

            permission.Module = definition.Module;
            permission.Action = definition.Action;
            permission.Risk = definition.Risk.ToString();
            permission.IsActive = true;
            permission.IsDeprecated = false;
        }

        await _context.SaveChangesAsync();
    }

    private async Task EnsureCriticalOwnerMappingsAsync(Guid ownerRoleId)
    {
        var mappings = await _context
            .RolePermissions.Where(mapping =>
                mapping.RoleId == ownerRoleId
                && CapabilityCatalog.CriticalOwnerKeys.Contains(mapping.PermissionKey)
            )
            .ToDictionaryAsync(mapping => mapping.PermissionKey, StringComparer.Ordinal);

        foreach (var capability in CapabilityCatalog.CriticalOwnerKeys)
        {
            if (mappings.TryGetValue(capability, out var mapping))
            {
                mapping.IsActive = true;
            }
            else
            {
                _context.RolePermissions.Add(
                    new RolePermission
                    {
                        RoleId = ownerRoleId,
                        PermissionKey = capability,
                        IsActive = true,
                    }
                );
            }
        }
    }

    private Task<bool> HasActiveOwnerAsync() =>
        ProtectedOwnerResolver.ActiveUsers(_context).AnyAsync();

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = string.Join(
            ", ",
            result.Errors.Select(error => error.Code).Order(StringComparer.Ordinal)
        );

        throw new InvalidOperationException(
            $"Identity setup failed while attempting to {operation}. {errors}"
        );
    }
}
