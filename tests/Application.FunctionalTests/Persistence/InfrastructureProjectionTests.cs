using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Audit;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Persistence;

public sealed class InfrastructureProjectionTests : TestBase
{
    private const string UserId = "00000000-0000-0000-0000-000000000123";

    [Test]
    public async Task CapabilityHttpMappingShouldPreserveCatalogAndOwnerAccessBoundary()
    {
        var ownerId = await TestApp.RunAsOwnerAsync();
        var staffId = await TestApp.RunAsUserAsync(
            "capability-metadata-staff@local",
            "SyntheticCredential1234!",
            []
        );
        using var allowed = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(ownerId),
            HttpMethod.Get,
            "/api/v1/access/capabilities"
        );

        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = await allowed.Content.ReadFromJsonAsync<CapabilityResponse[]>();
        items.ShouldBe(
            CapabilityCatalog
                .All.Select(value => new CapabilityResponse(
                    value.Key,
                    value.Module,
                    value.Action,
                    CapabilityCatalog.IsPropertyEligible(value.Key)
                ))
                .ToArray()
        );

        using var denied = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(staffId),
            HttpMethod.Get,
            "/api/v1/access/capabilities"
        );
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [TestCase("login", "email", "display", "login", "display")]
    [TestCase("login", "email", null, "login", "login")]
    [TestCase(null, "email", null, "email", "email")]
    [TestCase(null, null, null, UserId, UserId)]
    [TestCase("", "email", null, "", "")]
    [TestCase(null, "", null, "", "")]
    [TestCase("login", "email", "", "login", "")]
    public async Task AccountAdapterShouldProjectFallbacksAndMetadataWithoutLoadingCredentials(
        string? login,
        string? email,
        string? displayName,
        string expectedLogin,
        string expectedDisplayName
    )
    {
        var createdAt = new DateTimeOffset(2026, 10, 16, 3, 0, 0, TimeSpan.Zero);
        var user = new ApplicationUser
        {
            Id = Guid.Parse(UserId),
            UserName = login,
            Email = email,
            DisplayName = displayName,
            IsActive = false,
            CreatedAtUtc = createdAt,
            CreatedByUserId = Guid.NewGuid(),
            LastModifiedAtUtc = createdAt.AddMinutes(1),
            LastModifiedByUserId = Guid.NewGuid(),
            PasswordHash = "synthetic-password-hash",
            SecurityStamp = "synthetic-security-stamp",
        };
        await TestApp.AddAsync(user);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        var capture = new ProjectionSqlCapture();
        await using var context = CreateContext(capture);
        var store = new UserAccountStore(
            context,
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            mapper
        );

        var snapshot = await store.GetAsync(user.Id, CancellationToken.None);

        snapshot.ShouldBe(
            new UserAccountSnapshot(
                user.Id,
                expectedLogin,
                expectedDisplayName,
                false,
                user.AccessVersion,
                createdAt,
                user.CreatedByUserId,
                createdAt.AddMinutes(1),
                user.LastModifiedByUserId
            )
        );
        var sql = capture.Commands.Single();
        sql.ShouldContain("WHERE");
        sql.ShouldNotContain("\"PasswordHash\"");
        sql.ShouldNotContain("\"SecurityStamp\"");
        sql.ShouldNotContain("\"PhoneNumber\"");
        sql.ShouldNotContain("\"NormalizedUserName\"");
        sql.ShouldNotContain("\"NormalizedEmail\"");
        sql.ShouldNotContain("JOIN");
        context.ChangeTracker.Entries().ShouldBeEmpty();
        (await store.GetAsync(Guid.NewGuid(), CancellationToken.None)).ShouldBeNull();
    }

    [Test]
    public async Task AuditAdapterShouldPreserveSummaryDetailAndEmptyNameCursorWithoutOverfetch()
    {
        var users = new[]
        {
            new ApplicationUser
            {
                DisplayName = null,
                UserName = "first",
                IsActive = false,
            },
            new ApplicationUser { DisplayName = null, UserName = "second" },
        };
        foreach (var user in users)
        {
            await TestApp.AddAsync(user);
        }
        var propertyId = Guid.NewGuid();
        var eventIds = new List<Guid>();
        using (var seedScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var seedContext = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var user in users)
            {
                eventIds.Add(
                    await HistoricalAuditFixture.AppendAsync(
                        seedContext,
                        new AuditEventDraft(
                            new AuditActorSnapshot(
                                "User",
                                user.Id,
                                [],
                                [Capabilities.PropertyManage]
                            ),
                            "property.update",
                            Capabilities.PropertyManage,
                            "Property",
                            Guid.NewGuid(),
                            propertyId,
                            "workflow",
                            [new AuditFieldChange("Name", null, "set")],
                            BusinessReason: "private-reason",
                            ResourceReference: "P-REF"
                        )
                    )
                );
            }
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        var capture = new ProjectionSqlCapture();
        await using var context = CreateContext(capture);
        var store = new AuditReadStore(context, mapper);
        var propertyScope = new PropertyScope(false, new HashSet<Guid> { propertyId });
        var filters = new AuditFilters(PropertyId: propertyId, Limit: 1);

        var summaries = await store.ReadEventsAsync(
            propertyScope,
            filters,
            null,
            CancellationToken.None
        );

        summaries.Count.ShouldBe(2); // limit + 1 is retained for the caller's HasMore calculation.
        summaries.Select(value => value.Id).ShouldBe(eventIds, ignoreOrder: true);
        capture.Commands.Count.ShouldBe(2);
        var summarySql = capture.Commands.Single(sql =>
            sql.Contains("FROM \"AuditEvents\"", StringComparison.Ordinal)
        );
        var nameSql = capture.Commands.Single(sql =>
            sql.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal)
        );
        nameSql.ShouldContain("DisplayName");
        nameSql.ShouldNotContain("PasswordHash");
        nameSql.ShouldNotContain("UserName");
        nameSql.ShouldNotContain("Email");
        summarySql.ShouldContain("WHERE");
        summarySql.ShouldContain("ORDER BY");
        summarySql.ShouldContain("LIMIT");
        foreach (
            var column in new[]
            {
                "ActorRolesJson",
                "ActorCapabilitiesJson",
                "ChangesJson",
                "BusinessReason",
                "TraceId",
                "RequiredCapability",
            }
        )
        {
            summarySql.ShouldNotContain($"\"{column}\"");
        }
        summarySql.ShouldNotContain("COUNT(");
        summarySql.ShouldNotContain("OFFSET");

        capture.Commands.Clear();
        var actors = await store.ReadActorsAsync(
            propertyScope,
            filters,
            null,
            CancellationToken.None
        );
        actors
            .Select(value => value.Id)
            .ShouldBe(users.Select(value => value.Id).Order().ToArray());
        actors.All(value => value.DisplayName == "").ShouldBeTrue();
        actors.Single(value => value.Id == users[0].Id).IsActive.ShouldBeFalse();
        var actorSql = capture.Commands.Single();
        actorSql.ShouldContain("EXISTS");
        actorSql.ShouldContain("LIMIT");
        actorSql.ShouldNotContain("\"PasswordHash\"");
        actorSql.ShouldNotContain("\"UserName\"");
        actorSql.ShouldNotContain("\"Email\"");
        actorSql.ShouldNotContain("COUNT(");
        actorSql.ShouldNotContain("OFFSET");
        var cursor = new AuditCursor(
            1,
            "actors",
            Guid.NewGuid(),
            Guid.NewGuid(),
            filters,
            actors[0].Id,
            LastDisplayName: ""
        );
        var next = await store.ReadActorsAsync(
            propertyScope,
            filters,
            cursor,
            CancellationToken.None
        );
        next.ShouldBe([actors[1]]);

        var detail = await store.ReadDetailAsync(
            propertyScope,
            summaries[0].Id,
            CancellationToken.None
        );
        detail.ShouldNotBeNull();
        detail.Event.ShouldBe(summaries[0]);
        detail.BusinessReason.ShouldBe("private-reason");
        detail.Changes.ShouldBe([new AuditFieldChange("Name", null, "set")]);
        detail.Actor.Capabilities.ShouldBe([Capabilities.PropertyManage]);
        context.ChangeTracker.Entries().ShouldBeEmpty();
    }

    private static ApplicationDbContext CreateContext(ProjectionSqlCapture capture) =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(FunctionalTestSetup.ConnectionString)
                .AddInterceptors(capture)
                .Options
        );

    private sealed class ProjectionSqlCapture : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
