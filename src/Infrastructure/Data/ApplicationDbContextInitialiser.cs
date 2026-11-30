using BHMS_Backend.Application.Common.Auditing;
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

    private readonly AuditRecorder _audit;

    public ApplicationDbContextInitialiser(
        ILogger<ApplicationDbContextInitialiser> logger,
        ApplicationDbContext context,
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IOptions<BootstrapOwnerOptions> bootstrapOwner,
        AuditRecorder audit
    )
    {
        _logger = logger;
        _context = context;
        _roleManager = roleManager;
        _userManager = userManager;
        _bootstrapOwner = bootstrapOwner.Value;
        _audit = audit;
    }

    public async Task MigrateAsync()
    {
        try
        {
            await _context.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            _logger.MigrationFailed(ex.GetType().Name);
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
            _logger.SeedingFailed(ex.GetType().Name);
            throw;
        }
    }

    public async Task TrySeedAsync()
    {
        foreach (var roleName in Roles.DefaultProfiles)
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
        }

        if (!_bootstrapOwner.Enabled)
        {
            return;
        }

        if (await HasActiveOwnerAsync())
        {
            _logger.BootstrapOwnerSkipped();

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

        _audit.System(
            AuditAction.BootstrapOwner,
            AuditResourceType.User,
            owner.Id,
            UserAuditDefinitions.Bootstrapped(Roles.Owner)
        );
        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        _logger.BootstrapOwnerCreated();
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
