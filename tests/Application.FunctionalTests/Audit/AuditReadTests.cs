using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using MediatR;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Audit;

public sealed class AuditReadTests : TestBase
{
    [Test]
    public async Task ReadRejectionsAndMetadataShouldNeverAppendDeniedEvents()
    {
        var owner = await UserAsync("read-no-write-owner", Roles.Owner);
        var staff = await UserAsync("read-no-write-staff");
        await AppendAsync(owner, null);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var count = await db.AuditEvents.CountAsync();

        (await SendAsync(staff, new GetAuditEventsQuery())).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
        (await SendAsync(owner, new GetAuditEventsQuery(Cursor: "invalid"))).Error.Kind.ShouldBe(
            ApplicationErrorKind.Validation
        );
        (await SendAsync(owner, new GetAuditDetailQuery(Guid.NewGuid()))).Error.Kind.ShouldBe(
            ApplicationErrorKind.NotFound
        );
        (await SendAsync(owner, new GetAuditFilterOptionsQuery())).IsSuccess.ShouldBeTrue();

        (await db.AuditEvents.CountAsync()).ShouldBe(count);
        (
            await db.AuditEvents.AnyAsync(value => value.Outcome == AuditOutcome.Denied)
        ).ShouldBeFalse();
    }

    [Test]
    public async Task ReadersShouldSeeOnlyCurrentlyAuthorizedPropertiesAndOwnerOnlyGlobalHistory()
    {
        var owner = await UserAsync("audit-read-owner", Roles.Owner);
        var staff = await UserAsync("audit-read-cashier");
        var manager = await UserAsync("audit-read-manager");
        var p = await PropertyAsync("READ-P");
        var q = await PropertyAsync("READ-Q");
        await AssignAsync(owner, staff, Roles.CashierAccountant, p, q);
        await AssignAsync(owner, manager, Roles.Manager, p);
        var pEvent = await AppendAsync(owner, p, workflow: "cross-property");
        var qEvent = await AppendAsync(owner, q, workflow: "cross-property");
        var global = await AppendAsync(owner, null);
        (await SendAsync(staff, new GetAuditEventsQuery())).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
        ((await SendAsync(owner, new GetAuditEventsQuery())).ShouldSucceed()).Items.ShouldContain(
            x => x.Id == global
        );
        var managerPage = (
            await SendAsync(manager, new GetAuditEventsQuery(WorkflowReference: "cross-property"))
        ).ShouldSucceed();
        managerPage.Items.Select(x => x.Id).ShouldBe([pEvent]);

        foreach (var id in new[] { qEvent, global, Guid.NewGuid() })
        {
            (await SendAsync(manager, new GetAuditDetailQuery(id))).Error.Kind.ShouldBe(
                ApplicationErrorKind.NotFound
            );
        }

        (await SendAsync(manager, new GetAuditEventsQuery(PropertyId: q))).Error.Kind.ShouldBe(
            ApplicationErrorKind.NotFound
        );
        await AssignAsync(owner, staff, Roles.CashierAccountant, p, q, grantAt: q);
        var granted = (await SendAsync(staff, new GetAuditEventsQuery())).ShouldSucceed();
        granted.Items.All(x => x.PropertyId == q).ShouldBeTrue();
        granted.Items.ShouldContain(x => x.Id == qEvent);
        (await SendAsync(staff, new GetAuditEventsQuery(PropertyId: p))).Error.Kind.ShouldBe(
            ApplicationErrorKind.NotFound
        );
        await AssignAsync(owner, staff, Roles.CashierAccountant, p, q);
        (await SendAsync(staff, new GetAuditEventsQuery())).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
    }

    [Test]
    public async Task CursorShouldTraverseEqualTimestampsAndRejectFilterAndAccessChanges()
    {
        var owner = await UserAsync("audit-cursor-owner", Roles.Owner);
        var p = await PropertyAsync("CURSOR-P");
        var resource = Guid.NewGuid();

        for (var i = 0; i < 9; i++)
        {
            await AppendAsync(owner, p, resource);
        }

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Insert historical fixtures; never UPDATE append-only events to manufacture ties.
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ChangesJson")
                SELECT md5(i::text)::uuid, '2000-01-01T00:00:00.123456Z'::timestamptz, 'User', {owner}, '[]'::jsonb, '[]'::jsonb, 'property.update', 'Property', {resource}, {p}, 'Succeeded', '[]'::jsonb
                FROM generate_series(1, 8) i
                """
            );
        }
        var first = (
            await SendAsync(
                owner,
                new GetAuditEventsQuery(ResourceType: "Property", ResourceId: resource, Limit: 3)
            )
        ).ShouldSucceed();
        first.EffectiveFromUtc.ShouldBeNull();
        first.HasMore.ShouldBeTrue();
        var found = first.Items.Select(x => x.Id).ToList();
        var next = first.NextCursor;
        while (next is not null)
        {
            var page = (
                await SendAsync(owner, new GetAuditEventsQuery(Cursor: next))
            ).ShouldSucceed();
            found.AddRange(page.Items.Select(x => x.Id));
            next = page.NextCursor;
            page.EffectiveToUtc.ShouldBe(first.EffectiveToUtc);
        }
        found.Count.ShouldBe(17);
        found.Distinct().Count().ShouldBe(17);
        (
            await SendAsync(
                owner,
                new GetAuditEventsQuery(Action: "property.create", Cursor: first.NextCursor)
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        (await SendAsync(owner, new GetAuditEventsQuery(Cursor: "invalid"))).Error.Kind.ShouldBe(
            ApplicationErrorKind.Validation
        );
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(x => x.Id == owner)
                .ExecuteUpdateAsync(update =>
                    update.SetProperty(x => x.AccessVersion, Guid.NewGuid())
                );
        }
        (
            await SendAsync(owner, new GetAuditEventsQuery(Cursor: first.NextCursor))
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        (
            (
                await SendAsync(
                    owner,
                    new GetAuditEventsQuery(ResourceType: "Property", ResourceId: Guid.NewGuid())
                )
            ).ShouldSucceed()
        ).Items.ShouldBeEmpty();
    }

    [Test]
    public async Task ActorLookupShouldBeScopedAndIncludeInactiveActorsWithoutManagementPermission()
    {
        var owner = await UserAsync("audit-actor-owner", Roles.Owner);
        var reader = await UserAsync("audit-actor-reader");
        var visible = await UserAsync("audit-actor-visible");
        var hidden = await UserAsync("audit-actor-hidden");
        var p = await PropertyAsync("ACTOR-P");
        var q = await PropertyAsync("ACTOR-Q");
        await AssignAsync(owner, reader, Roles.Manager, p);
        await AppendAsync(visible, p);
        await AppendAsync(hidden, q);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(x => x.Id == visible)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(x => x.IsActive, false)
                        .SetProperty(x => x.DisplayName, "Visible actor")
                );
        }
        var page = (
            await SendAsync(reader, new GetAuditActorsQuery(PropertyId: p, Search: "visible"))
        ).ShouldSucceed();
        page.Items.Count.ShouldBe(1);
        page.Items[0].Id.ShouldBe(visible);
        page.Items[0].IsActive.ShouldBeFalse();
        (
            (await SendAsync(reader, new GetAuditActorsQuery(Search: "hidden"))).ShouldSucceed()
        ).Items.ShouldBeEmpty();
        (
            (await SendAsync(reader, new GetAuditEventsQuery(ActorId: hidden))).ShouldSucceed()
        ).Items.ShouldBeEmpty();
        var detail = (
            await SendAsync(reader, new GetAuditDetailQuery(await AppendAsync(visible, p)))
        ).ShouldSucceed();
        detail.Event.ActorId.ShouldBe(visible);
        detail.Event.ActorDisplayName.ShouldBe("Visible actor");
        var namedEvents = (
            await SendAsync(reader, new GetAuditEventsQuery(ActorId: visible))
        ).ShouldSucceed();
        namedEvents.Items.ShouldNotBeEmpty();
        namedEvents.Items.All(item => item.ActorDisplayName == "Visible actor").ShouldBeTrue();
        detail.Changes.Single(x => x.Name == "Secret").After.ShouldBeNull();
        detail.Changes.Single(x => x.Name == "Secret").IsRedacted.ShouldBeTrue();
        (await SendAsync(reader, new GetAuditActorsQuery(Limit: 51))).Error.Kind.ShouldBe(
            ApplicationErrorKind.Validation
        );
    }

    [Test]
    public async Task ActorCursorsAndDetailMaskingShouldFollowCurrentAccessAndInactiveAccountsShouldBeDenied()
    {
        var owner = await UserAsync("audit-mask-owner", Roles.Owner);
        var reader = await UserAsync("audit-mask-reader");
        var other = await UserAsync("audit-mask-other");
        var p = await PropertyAsync("MASK-P");
        await AssignAsync(owner, reader, Roles.CashierAccountant, p, grantAt: p);
        await AppendAsync(owner, p);
        await AppendAsync(other, p);
        var first = (await SendAsync(reader, new GetAuditActorsQuery(Limit: 1))).ShouldSucceed();
        first.HasMore.ShouldBeTrue();
        var second = (
            await SendAsync(reader, new GetAuditActorsQuery(Cursor: first.NextCursor))
        ).ShouldSucceed();
        second.Items[0].Id.ShouldNotBe(first.Items[0].Id);
        (
            await SendAsync(reader, new GetAuditEventsQuery(Cursor: first.NextCursor))
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await HistoricalAuditFixture.AppendAsync(
                context,
                new(
                    new("User", owner, [], []),
                    "property.deactivate",
                    Capabilities.PropertyManage,
                    "Property",
                    p,
                    p,
                    null,
                    [new("Status", "active", "inactive"), new("Unexpected", "secret", "secret")],
                    BusinessReason: "Restricted reason",
                    ResourceReference: "MASK-P"
                )
            );
            await context.SaveChangesAsync();
        }
        var eventId = (
            (
                await SendAsync(
                    reader,
                    new GetAuditEventsQuery(ResourceType: "Property", ResourceId: p)
                )
            ).ShouldSucceed()
        )
            .Items[0]
            .Id;
        var limited = (await SendAsync(reader, new GetAuditDetailQuery(eventId))).ShouldSucceed();
        limited.BusinessReason.ShouldBeNull();
        limited.IsBusinessReasonRedacted.ShouldBeTrue();
        limited.Changes.Single(x => x.Name == "Status").After.ShouldBe("inactive");
        limited.Changes.Single(x => x.Name == "Unexpected").IsRedacted.ShouldBeTrue();
        (
            (await SendAsync(owner, new GetAuditDetailQuery(eventId))).ShouldSucceed()
        ).BusinessReason.ShouldBe("Restricted reason");
        (
            (await SendAsync(reader, new GetAuditFilterOptionsQuery())).ShouldSucceed()
        ).Actions.ShouldContain(x => x.Code == "access.property.replace");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(x => x.Id == reader)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(x => x.IsActive, false)
                        .SetProperty(x => x.AccessVersion, Guid.NewGuid())
                );
        }
        (await SendAsync(reader, new GetAuditEventsQuery())).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
    }

    [Test]
    public async Task AccessValuesAndActorSnapshotsShouldFollowCurrentPermissionsAtEachProperty()
    {
        var owner = await UserAsync("visibility-owner", Roles.Owner);
        var auditReader = await UserAsync("visibility-auditor");
        var usersReader = await UserAsync("visibility-users");
        var rolesReader = await UserAsync("visibility-roles");
        var p = await PropertyAsync("VISIBILITY-P");
        var q = await PropertyAsync("VISIBILITY-Q");
        await AssignCapabilitiesAsync(owner, auditReader, p, q, []);
        await AssignCapabilitiesAsync(owner, usersReader, p, q, [Capabilities.AccessUsersManage]);
        await AssignCapabilitiesAsync(owner, rolesReader, p, q, [Capabilities.AccessRolesManage]);
        var memberEvent = await AppendAccessAsync(
            owner,
            p,
            AuditAction.ReplacePropertyAccess,
            "User",
            "Grants"
        );
        var roleEvent = await AppendAccessAsync(
            owner,
            p,
            AuditAction.SetRoleCapabilities,
            "Role",
            "Capabilities"
        );
        var otherPropertyEvent = await AppendAccessAsync(
            owner,
            q,
            AuditAction.ReplacePropertyAccess,
            "User",
            "Grants"
        );

        foreach (var reader in new[] { auditReader, usersReader, rolesReader, owner })
        {
            var member = (
                await SendAsync(reader, new GetAuditDetailQuery(memberEvent))
            ).ShouldSucceed();
            var role = (
                await SendAsync(reader, new GetAuditDetailQuery(roleEvent))
            ).ShouldSucceed();
            member.Changes.Single().IsRedacted.ShouldBe(reader != usersReader && reader != owner);
            role.Changes.Single().IsRedacted.ShouldBe(reader == auditReader);
            member.IsActorAccessRedacted.ShouldBe(reader == auditReader);
            member
                .Actor.Roles.Single()
                .Name.ShouldBe(reader == auditReader ? string.Empty : "Historical role");
            member.Actor.Capabilities.Count.ShouldBe(reader == auditReader ? 0 : 1);
            member.Actor.Roles.Single().Id.ShouldNotBe(Guid.Empty);
        }
        // Users administration at P must not reveal values at Q, where only audit is granted.
        (
            (
                await SendAsync(usersReader, new GetAuditDetailQuery(otherPropertyEvent))
            ).ShouldSucceed()
        )
            .Changes.Single()
            .IsRedacted.ShouldBeTrue();
        await AssignCapabilitiesAsync(owner, usersReader, p, q, []);
        var revoked = (
            await SendAsync(usersReader, new GetAuditDetailQuery(memberEvent))
        ).ShouldSucceed();
        revoked.Changes.Single().IsRedacted.ShouldBeTrue();
        revoked.IsActorAccessRedacted.ShouldBeTrue();
        // Actor lookup remains usable without administration privileges.
        (
            (await SendAsync(auditReader, new GetAuditActorsQuery(PropertyId: p))).ShouldSucceed()
        ).Items.ShouldContain(actor => actor.Id == owner);
    }

    [Test]
    public async Task UnknownEventsAndUnexpectedActionFieldsShouldRemainReadableButMasked()
    {
        var owner = await UserAsync("visibility-unknown-owner", Roles.Owner);
        var p = await PropertyAsync("VISIBILITY-UNKNOWN");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // "access.development.reset" was removed from the catalog; its old events stay readable.
            foreach (
                var action in new[]
                {
                    "historical.unknown",
                    "access.development.reset",
                    AuditAction.UpdateProperty,
                }
            )
            {
                await HistoricalAuditFixture.AppendAsync(
                    context,
                    new(
                        new(
                            "User",
                            owner,
                            [new(Guid.NewGuid(), "Historical role")],
                            [Capabilities.PropertyRead]
                        ),
                        action,
                        Capabilities.PropertyManage,
                        "Property",
                        p,
                        p,
                        null,
                        [
                            new("Status", "active", "inactive"),
                            new("Address", "set", "unexpected raw value"),
                        ],
                        BusinessReason: "Unexpected reason",
                        ResourceReference: "Unexpected reference"
                    )
                );
            }

            await context.SaveChangesAsync();
        }
        var events = (
            await SendAsync(owner, new GetAuditEventsQuery(ResourceType: "Property", ResourceId: p))
        ).ShouldSucceed();
        events.Items.Count.ShouldBe(3);

        foreach (var item in events.Items)
        {
            item.ResourceReference.ShouldBeNull();
            var detail = (await SendAsync(owner, new GetAuditDetailQuery(item.Id))).ShouldSucceed();
            detail
                .Changes.All(change =>
                    change.IsRedacted && change.Before is null && change.After is null
                )
                .ShouldBeTrue();
            detail.IsBusinessReasonRedacted.ShouldBeTrue();
            detail.IsActorAccessRedacted.ShouldBe(item.Action != AuditAction.UpdateProperty);
        }
    }

    [Test]
    public async Task FixedUpperBoundaryShouldExcludeLaterInsertsAndHistoricalMissingResourcesShouldRemainReadable()
    {
        var owner = await UserAsync("audit-append-owner", Roles.Owner);
        var p = await PropertyAsync("APPEND-P");
        var resource = Guid.NewGuid();

        for (var i = 0; i < 4; i++)
        {
            await AppendAsync(owner, p, resource);
        }

        using var pendingScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var pendingContext =
            pendingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var pendingTransaction = await pendingContext.Database.BeginTransactionAsync();
        pendingScope
            .ServiceProvider.GetRequiredService<IAuditService>()
            .StageSucceeded(
                new(
                    new("User", owner, [], []),
                    "property.update",
                    Capabilities.PropertyManage,
                    "Property",
                    resource,
                    p,
                    null,
                    []
                )
            );
        await pendingContext.SaveChangesAsync();
        var first = (
            await SendAsync(
                owner,
                new GetAuditEventsQuery(ResourceType: "Property", ResourceId: resource, Limit: 2)
            )
        ).ShouldSucceed();
        await pendingTransaction.CommitAsync();
        var later = await AppendAsync(owner, p, resource);
        var second = (
            await SendAsync(owner, new GetAuditEventsQuery(Cursor: first.NextCursor))
        ).ShouldSucceed();
        first.Items.Concat(second.Items).Count().ShouldBe(4);
        first.Items.Concat(second.Items).ShouldNotContain(x => x.Id == later);
        // A staged-before-cutoff event committed above the cursor is visible after refresh.
        (
            (
                await SendAsync(
                    owner,
                    new GetAuditEventsQuery(ResourceType: "Property", ResourceId: resource)
                )
            ).ShouldSucceed()
        ).Items.Count.ShouldBe(6);
        var missingProperty = Guid.NewGuid();
        var historical = await AppendAsync(owner, missingProperty);
        (
            (await SendAsync(owner, new GetAuditDetailQuery(historical))).ShouldSucceed()
        ).Event.PropertyId.ShouldBe(missingProperty);
    }

    [Test]
    public async Task HttpAndOpenApiShouldExposeBoundedReadContractsWithoutWritingAudit()
    {
        var owner = await UserAsync("audit-http-owner", Roles.Owner);
        var p = await PropertyAsync("HTTP-AUDIT");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(user => user.Id == owner)
                .ExecuteUpdateAsync(update =>
                    update.SetProperty(user => user.DisplayName, "HTTP audit actor")
                );
        }
        await AppendAsync(owner, p);
        using var login = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = "audit-http-owner@local", Password = "CapabilityTesting1234!" }
        );
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<AccessTokenResponse>())!.AccessToken;
        var before = await TestApp.CountAsync<AuditEvent>();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/audit-events?limit=1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.TryGetProperty("totalCount", out _).ShouldBeFalse();
        body.RootElement.GetProperty("items").GetArrayLength().ShouldBe(1);
        var eventId = body.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        body.RootElement.GetProperty("items")[0]
            .GetProperty("actor")
            .GetProperty("currentDisplayName")
            .GetString()
            .ShouldBe("HTTP audit actor");
        using var detailRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/audit-events/{eventId:D}"
        );
        detailRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var detailResponse = await FunctionalTestSetup.Client.SendAsync(detailRequest);
        detailResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var detailBody = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
        detailBody
            .RootElement.GetProperty("actorAccessSnapshot")
            .GetProperty("isRedacted")
            .GetBoolean()
            .ShouldBeFalse();
        detailBody
            .RootElement.GetProperty("event")
            .GetProperty("actor")
            .GetProperty("currentDisplayName")
            .GetString()
            .ShouldBe("HTTP audit actor");
        (await TestApp.CountAsync<AuditEvent>()).ShouldBe(before);
        using var badRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/audit-events?limit=101"
        );
        badRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var badResponse = await FunctionalTestSetup.Client.SendAsync(badRequest);
        badResponse.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await badResponse.Content.ReadAsStringAsync()).ShouldContain("validation_failed");
        using var api = JsonDocument.Parse(
            await FunctionalTestSetup.Client.GetStringAsync("/openapi/v1.json")
        );

        foreach (var suffix in new[] { "", "/{eventId}", "/actors", "/filter-options" })
        {
            api.RootElement.GetProperty("paths")
                .GetProperty("/api/v1/audit-events" + suffix)
                .GetProperty("get")
                .GetProperty("responses")
                .TryGetProperty("200", out _)
                .ShouldBeTrue();
        }

        api.RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("AuditActorAccessSnapshotResponse")
            .GetProperty("properties")
            .GetProperty("isRedacted")
            .GetProperty("type")
            .GetString()
            .ShouldBe("boolean");
    }

    private static async Task AssignCapabilitiesAsync(
        Guid owner,
        Guid reader,
        Guid p,
        Guid q,
        string[] extra
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var role = await RoleAsync(scope, Roles.CashierAccountant);
        (
            await access.SetUserAccessAsync(
                owner,
                reader,
                await access.GetAccessVersionAsync(reader),
                false,
                [
                    new(p, role.Id, new[] { Capabilities.AuditRead }.Concat(extra).ToArray()),
                    new(q, role.Id, [Capabilities.AuditRead]),
                ]
            )
        ).ShouldSucceed();
    }

    private static async Task<Guid> AppendAccessAsync(
        Guid owner,
        Guid property,
        string action,
        string resource,
        string field
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resourceId = Guid.NewGuid();
        await HistoricalAuditFixture.AppendAsync(
            context,
            new(
                new(
                    "User",
                    owner,
                    [new(Guid.NewGuid(), "Historical role")],
                    [Capabilities.PropertyRead]
                ),
                action,
                resource == "Role"
                    ? Capabilities.AccessRolesManage
                    : Capabilities.AccessUsersManage,
                resource,
                resourceId,
                property,
                null,
                [new(field, null, Capabilities.PropertyRead)]
            )
        );
        await context.SaveChangesAsync();

        return await context
            .AuditEvents.Where(value => value.ResourceId == resourceId)
            .Select(value => value.Id)
            .SingleAsync();
    }

    private static async Task<Result<T>> SendAsync<T>(Guid actor, IRequest<Result<T>> request)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        ((TestCurrentUser)scope.ServiceProvider.GetRequiredService<IUser>()).OverrideId = actor;

        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private static async Task AssignAsync(
        Guid owner,
        Guid user,
        string roleName,
        Guid p,
        Guid? q = null,
        Guid? grantAt = null
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var role = await RoleAsync(scope, roleName);
        var properties = q.HasValue ? new[] { p, q.Value } : new[] { p };
        (
            await access.SetUserAccessAsync(
                owner,
                user,
                await access.GetAccessVersionAsync(user),
                false,
                properties
                    .Select(id => new PropertyAccessAssignment(
                        id,
                        role.Id,
                        id == grantAt ? [Capabilities.AuditRead] : []
                    ))
                    .ToArray()
            )
        ).ShouldSucceed();
    }

    private static async Task<Guid> AppendAsync(
        Guid actor,
        Guid? property,
        Guid? resource = null,
        string? workflow = null
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resourceId = resource ?? Guid.NewGuid();
        await HistoricalAuditFixture.AppendAsync(
            context,
            new(
                new("User", actor, [], []),
                "property.update",
                Capabilities.PropertyManage,
                "Property",
                resourceId,
                property,
                workflow,
                [new("Name", "prior", "current"), new("Secret", null, "must-not-leak")]
            )
        );
        await context.SaveChangesAsync();

        return await context
            .AuditEvents.Where(x => x.ResourceId == resourceId)
            .OrderByDescending(x => x.OccurredAtUtc)
            .Select(x => x.Id)
            .FirstAsync();
    }
}
