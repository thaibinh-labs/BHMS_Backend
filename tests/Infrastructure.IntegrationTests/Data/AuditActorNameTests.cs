using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [TestCase(1)]
    [TestCase(50)]
    [TestCase(100)]
    public async Task ActorNamesShouldUseOnePageBoundedQueryWithoutLookaheadOrUnscopedActors(
        int limit
    )
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var property = Guid.NewGuid();
        var otherProperty = Guid.NewGuid();
        var actor = new ApplicationUser
        {
            DisplayName = " Current inactive actor ",
            IsActive = false,
        };
        var lookahead = new ApplicationUser { DisplayName = "Lookahead actor" };
        var hidden = new ApplicationUser { DisplayName = "Other Property actor" };
        context.Users.AddRange(actor, lookahead, hidden);
        await context.SaveChangesAsync();
        var resource = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ChangesJson")
            SELECT md5(({resource}::text || i::text))::uuid, '2001-01-01T00:00:00Z'::timestamptz - i * interval '1 second',
                'User', CASE WHEN i = {limit
                + 1} THEN {lookahead.Id} ELSE {actor.Id} END, '[]'::jsonb, '[]'::jsonb,
                'historical.unknown', 'Property', {resource}, {property}, 'Succeeded', '[]'::jsonb
            FROM generate_series(1, {limit + 1}) i
            """
        );
        await InsertActorNameEventAsync(context, otherProperty, "User", hidden.Id);
        var store = new AuditReadStore(context, s_mapper);
        var scope = new PropertyScope(false, new HashSet<Guid> { property });
        var filters = new AuditFilters(ToUtc: DateTimeOffset.UtcNow, Limit: limit);
        capture.Commands.Clear();
        capture.ActorIdBatches.Clear();

        var rows = await store.ReadEventsAsync(scope, filters, null, CancellationToken.None);

        rows.Count.ShouldBe(limit + 1);
        rows.Take(limit)
            .All(row => row.ActorDisplayName == " Current inactive actor ")
            .ShouldBeTrue();
        rows.Last().ActorId.ShouldBe(lookahead.Id);
        rows.Last().ActorDisplayName.ShouldBeNull();
        capture.Commands.Count.ShouldBe(2);
        capture.ActorIdBatches.Count.ShouldBe(1);
        capture.ActorIdBatches.Single().ShouldBe([actor.Id]);
        var nameSql = capture.Commands.Single(sql =>
            sql.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal)
        );
        nameSql.ShouldNotContain("PasswordHash");
        nameSql.ShouldNotContain("Email");
        nameSql.ShouldNotContain("UserName");
        nameSql.ShouldNotContain("IsActive");
        var eventSql = capture.Commands.Single(sql =>
            sql.Contains("FROM \"AuditEvents\"", StringComparison.Ordinal)
        );
        eventSql.ShouldContain("LIMIT");
        eventSql.ShouldNotContain("ChangesJson");
        eventSql.ShouldNotContain("ActorRolesJson");
        eventSql.ShouldNotContain("ActorCapabilitiesJson");
        eventSql.ShouldNotContain("OFFSET");
        eventSql.ShouldNotContain("count(");
        var eventId = rows[0].Id;
        var recorded = await context
            .AuditEvents.AsNoTracking()
            .SingleAsync(row => row.Id == eventId);
        var detail = await store.ReadDetailAsync(scope, eventId, CancellationToken.None);
        detail!.Event.ActorDisplayName.ShouldBe(" Current inactive actor ");
        await context
            .Users.Where(user => user.Id == actor.Id)
            .ExecuteUpdateAsync(update =>
                update.SetProperty(user => user.DisplayName, "Renamed actor")
            );
        var renamed = await store.ReadDetailAsync(scope, eventId, CancellationToken.None);
        renamed!.Event.ActorDisplayName.ShouldBe("Renamed actor");
        (
            await context.AuditEvents.AsNoTracking().SingleAsync(row => row.Id == eventId)
        ).ShouldBeEquivalentTo(recorded);
        capture.Commands.Clear();
        capture.ActorIdBatches.Clear();

        (
            await store.ReadDetailAsync(
                new(false, new HashSet<Guid>()),
                eventId,
                CancellationToken.None
            )
        ).ShouldBeNull();

        capture.Commands.Count.ShouldBe(1);
        capture.ActorIdBatches.ShouldBeEmpty();
    }

    [TestCase(null, "User", true)]
    [TestCase("", "User", true)]
    [TestCase("   ", "User", true)]
    [TestCase("Missing actor", "User", false)]
    [TestCase("System name must not leak", "System", true)]
    [TestCase("Unsupported kind must not leak", "Automation", true)]
    public async Task UnusableActorNamesShouldRemainNullWithoutRemovingEvents(
        string? name,
        string kind,
        bool exists
    )
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var actor = new ApplicationUser { DisplayName = name };
        if (exists)
        {
            context.Users.Add(actor);
            await context.SaveChangesAsync();
        }
        var property = Guid.NewGuid();
        var eventId = await InsertActorNameEventAsync(context, property, kind, actor.Id);
        var store = new AuditReadStore(context, s_mapper);
        var scope = new PropertyScope(false, new HashSet<Guid> { property });
        capture.Commands.Clear();

        var rows = await store.ReadEventsAsync(
            scope,
            new(ToUtc: DateTimeOffset.UtcNow, Limit: 50),
            null,
            CancellationToken.None
        );
        var detail = await store.ReadDetailAsync(scope, eventId, CancellationToken.None);

        rows.Single().Id.ShouldBe(eventId);
        rows.Single().ActorId.ShouldBe(actor.Id);
        rows.Single().ActorDisplayName.ShouldBeNull();
        detail!.Event.ActorDisplayName.ShouldBeNull();
        capture.Commands.Count.ShouldBe(kind == "User" ? 4 : 2);
        capture.ActorIdBatches.Count.ShouldBe(kind == "User" ? 2 : 0);
    }

    [Test]
    public async Task EmptyAndUnidentifiedActorPagesShouldNotQueryUsers()
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var property = Guid.NewGuid();
        var store = new AuditReadStore(context, s_mapper);
        var scope = new PropertyScope(false, new HashSet<Guid> { property });
        capture.Commands.Clear();

        (
            await store.ReadEventsAsync(
                scope,
                new(ToUtc: DateTimeOffset.UtcNow, Limit: 50),
                null,
                CancellationToken.None
            )
        ).ShouldBeEmpty();

        capture.Commands.Count.ShouldBe(1);
        var eventId = await InsertActorNameEventAsync(context, property, "System", null);
        capture.Commands.Clear();
        (
            await store.ReadEventsAsync(
                scope,
                new(ToUtc: DateTimeOffset.UtcNow, Limit: 50),
                null,
                CancellationToken.None
            )
        )
            .Single()
            .ActorDisplayName.ShouldBeNull();
        (
            await store.ReadDetailAsync(scope, eventId, CancellationToken.None)
        )!.Event.ActorDisplayName.ShouldBeNull();
        capture.Commands.Count.ShouldBe(2);
        capture.ActorIdBatches.ShouldBeEmpty();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ActorNameLookupFailuresShouldPropagate(bool cancel)
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var property = Guid.NewGuid();
        await InsertActorNameEventAsync(context, property, "User", Guid.NewGuid());
        using var cancellation = new CancellationTokenSource();
        capture.OnActorRead = token =>
        {
            if (cancel)
            {
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
            }
            throw new InvalidOperationException("Synthetic actor lookup failure.");
        };
        var store = new AuditReadStore(context, s_mapper);
        var scope = new PropertyScope(false, new HashSet<Guid> { property });

        if (cancel)
        {
            await Should.ThrowAsync<OperationCanceledException>(() =>
                store.ReadEventsAsync(
                    scope,
                    new(ToUtc: DateTimeOffset.UtcNow, Limit: 50),
                    null,
                    cancellation.Token
                )
            );
        }
        else
        {
            await Should.ThrowAsync<InvalidOperationException>(() =>
                store.ReadEventsAsync(
                    scope,
                    new(ToUtc: DateTimeOffset.UtcNow, Limit: 50),
                    null,
                    cancellation.Token
                )
            );
        }
        capture.ActorIdBatches.Count.ShouldBe(1);
    }

    private static async Task<Guid> InsertActorNameEventAsync(
        ApplicationDbContext context,
        Guid property,
        string kind,
        Guid? actor
    )
    {
        var id = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ChangesJson")
            VALUES ({id}, {DateTimeOffset.UtcNow}, {kind}, {actor}, '[]'::jsonb, '[]'::jsonb, 'historical.unknown', 'Property', {id}, {property}, 'Succeeded', '[]'::jsonb)
            """
        );
        return id;
    }
}
