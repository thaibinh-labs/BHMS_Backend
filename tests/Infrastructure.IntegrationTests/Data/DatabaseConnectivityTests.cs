using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Shared;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    private DistributedApplication? _app;
    private string _connectionString = null!;

    [OneTimeSetUp]
    public async Task StartPostgres()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.TestAppHost>(
            args: [],
            configureBuilder: (options, _) =>
            {
                options.DisableDashboard = true;
            }
        );

        builder.Configuration["ASPIRE_ALLOW_UNSECURED_TRANSPORT"] = "true";

        _app = await builder.BuildAsync(cts.Token).WaitAsync(cts.Token);
        await _app.StartAsync(cts.Token).WaitAsync(cts.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(Services.Database, cts.Token);

        _connectionString = (await _app.GetConnectionStringAsync(Services.Database))!;
    }

    [OneTimeTearDown]
    public async Task StopPostgres()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    [Test]
    public async Task PostgreSqlAdapterShouldConnectAndApplyLatestMigration()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        await using var context = new ApplicationDbContext(options);

        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();

        (await context.Database.CanConnectAsync()).ShouldBeTrue();
        var committedMigrations = context.Database.GetMigrations().ToArray();
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToArray();

        committedMigrations.ShouldNotBeEmpty();
        appliedMigrations.ShouldBe(committedMigrations);
        (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
    }

    [Test]
    public async Task UserPropertyScopeShouldUseCompositeIdentityAndRestrictiveRelationships()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connectionString)
            .Options;
        await using var context = new ApplicationDbContext(options);
        await context.Database.MigrateAsync();

        var entity = context.Model.FindEntityType(typeof(UserPropertyScope));
        entity.ShouldNotBeNull();
        entity
            .FindPrimaryKey()!
            .Properties.Select(property => property.Name)
            .ShouldBe(
                [nameof(UserPropertyScope.UserId), nameof(UserPropertyScope.PropertyId)],
                ignoreOrder: false
            );
        var foreignKeys = entity.GetForeignKeys().ToArray();
        foreignKeys.Length.ShouldBe(3);
        foreignKeys.ShouldContain(key =>
            key.PrincipalEntityType.ClrType == typeof(ApplicationRole)
        );
        var grant = context.Model.FindEntityType(typeof(UserPropertyGrant));
        grant.ShouldNotBeNull();
        grant.FindPrimaryKey()!.Properties.Count.ShouldBe(3);
        foreignKeys
            .All(foreignKey => foreignKey.DeleteBehavior == DeleteBehavior.Restrict)
            .ShouldBeTrue();
    }

    [Test]
    public async Task AuthorizationMigrationShouldRollbackAndReapplyOnPostgreSql()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connectionString)
            .Options;
        await using var context = new ApplicationDbContext(options);
        await context.Database.MigrateAsync();
        var migrations = context.Database.GetMigrations().ToArray();
        var migrator =
            Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(
                context
            );
        var authorizationIndex = Array.FindIndex(
            migrations,
            migration =>
                migration.EndsWith("_PropertyRolesAndDelegatedAccess", StringComparison.Ordinal)
        );
        await migrator.MigrateAsync(migrations[authorizationIndex - 1]);
        (await context.Database.GetAppliedMigrationsAsync()).ShouldNotContain(
            migrations[authorizationIndex]
        );
        await migrator.MigrateAsync();
        (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
    }
}
