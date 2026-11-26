using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Audit;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using MediatR;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class AccessAuditReferenceTests : TestBase
{
    [Test]
    public async Task HttpDetailShouldKeepRecordedValuesAndResolveOnlyNeutralCurrentReferences()
    {
        var owner = await UserAsync("neutral-owner", Roles.Owner);
        var staff = await UserAsync("neutral-staff");
        var p = await PropertyAsync("NEUTRAL-P");
        var q = await PropertyAsync("NEUTRAL-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var access = services.GetRequiredService<IAccessService>();
        var role = (
            await access.CreatePropertyRoleAsync(owner, p, "Cashier", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        var other = (
            await access.CreatePropertyRoleAsync(owner, q, "Manager", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [new(p, role.Id, [Capabilities.BillingManage])]
            )
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [
                    new(p, role.Id, [Capabilities.BillingManage]),
                    new(q, other.Id, [Capabilities.InvoiceManage]),
                ]
            )
        ).ShouldSucceed();
        var stored = await db
            .AuditEvents.AsNoTracking()
            .Where(value =>
                value.Action == AuditAction.ReplaceUserAccess && value.ResourceId == staff
            )
            .OrderByDescending(value => value.OccurredAtUtc)
            .ThenByDescending(value => value.Id)
            .FirstAsync();
        var evidence = stored.ChangesJson;
        var count = await db.AuditEvents.CountAsync();
        using var login = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = "neutral-owner@local", Password = "CapabilityTesting1234!" }
        );
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<AccessTokenResponse>())!.AccessToken;
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/audit-events/{stored.Id:D}"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var original = JsonSerializer.Deserialize<AuditFieldChange[]>(
            evidence,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        )!;
        var changes = json.RootElement.GetProperty("changes").EnumerateArray().ToArray();
        foreach (var change in original)
        {
            var returned = changes.Single(value =>
                value.GetProperty("name").GetString() == change.Name
            );
            returned.GetProperty("before").GetString().ShouldBe(change.Before);
            returned.GetProperty("after").GetString().ShouldBe(change.After);
            returned
                .EnumerateObject()
                .Select(value => value.Name)
                .ShouldBe(["name", "before", "after", "isRedacted"], ignoreOrder: true);
        }
        var references = json.RootElement.GetProperty("references").EnumerateArray().ToArray();
        references.Length.ShouldBe(4);
        references
            .Single(value =>
                value.GetProperty("type").GetString() == "Role"
                && value.GetProperty("id").GetGuid() == role.Id
            )
            .GetProperty("current")
            .GetProperty("name")
            .GetString()
            .ShouldBe("Cashier");

        var property = await db.Properties.SingleAsync(value => value.Id == p);
        property.UpdateDetails("Renamed property", property.Address, property.Description);
        await db.SaveChangesAsync();
        await db
            .Roles.Where(value => value.Id == role.Id)
            .ExecuteUpdateAsync(update =>
                update
                    .SetProperty(value => value.DisplayName, "Inactive renamed role")
                    .SetProperty(value => value.IsActive, false)
            );
        var detail = (await Send(owner, stored.Id)).ShouldSucceed();
        detail
            .References.Single(value => value.Type == "Role" && value.Id == role.Id)
            .Current!.Name.ShouldBe("Inactive renamed role");
        detail
            .References.Single(value => value.Type == "Property" && value.Id == p)
            .Current!.Name.ShouldBe("Renamed property");
        detail
            .Changes.Select(value => new AuditFieldChange(value.Name, value.Before, value.After))
            .ShouldBe(original);

        var capture = new ReadCounter();
        await using var lookupDb = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(db.Database.GetConnectionString())
                .AddInterceptors(capture)
                .Options
        );
        var store = new AuditReadStore(lookupDb, services.GetRequiredService<IMapper>());
        var document = (
            await store.ReadDetailAsync(
                new(true, new HashSet<Guid>()),
                stored.Id,
                CancellationToken.None
            )
        )!;
        var masked = services
            .GetRequiredService<AuditReadProjector>()
            .Detail(document, new(true, null, []))
            .ShouldSucceed();
        capture.Reads = 0;
        await new AccessAuditReferenceEnricher(store, access).EnrichAsync(
            masked,
            new(owner, await access.GetAccessVersionAsync(owner), new(true, new HashSet<Guid>())),
            CancellationToken.None
        );
        capture.Reads.ShouldBe(
            2,
            "Property and Role identity queries are batched across both sides."
        );
        (
            await db.AuditEvents.AsNoTracking().SingleAsync(value => value.Id == stored.Id)
        ).ChangesJson.ShouldBe(evidence);
        (await db.AuditEvents.CountAsync()).ShouldBe(count);

        var staffRecord = await db.Users.SingleAsync(value => value.Id == staff);
        staffRecord.DisplayName = "Staff current name";
        await db.SaveChangesAsync();
        (await access.ResetDevelopmentAccessAsync(owner)).ShouldSucceed();
        var reset = await db
            .AuditEvents.AsNoTracking()
            .SingleAsync(value => value.Action == AuditAction.ResetDevelopmentAccess);
        var resetDetail = (await Send(owner, reset.Id)).ShouldSucceed();
        resetDetail.Changes.Single().Before.ShouldBeNull();
        resetDetail.Changes.Single().After.ShouldBe(staff.ToString("D"));
        resetDetail
            .References.Single()
            .ShouldBe(new AuditReferenceDto("User", staff, null, new(null, "Staff current name")));
    }

    [Test]
    public async Task RoleReferencesShouldRespectOwnershipProtectionAndMaskingAtTheEventProperty()
    {
        var owner = await UserAsync("reference-scope-owner", Roles.Owner);
        var reader = await UserAsync("reference-scope-reader");
        var staff = await UserAsync("reference-scope-staff");
        var p = await PropertyAsync("REF-P");
        var q = await PropertyAsync("REF-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var access = services.GetRequiredService<IAccessService>();
        var local = (
            await access.CreatePropertyRoleAsync(
                owner,
                p,
                "Local cashier",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        var foreign = (
            await access.CreatePropertyRoleAsync(
                owner,
                q,
                "Other Property secret",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        var admin = (
            await access.CreatePropertyRoleAsync(
                owner,
                p,
                "Local admin",
                [Capabilities.PropertyRead, Capabilities.AuditRead, Capabilities.AccessUsersManage]
            )
        ).ShouldSucceed();
        var audit = (
            await access.CreatePropertyRoleAsync(
                owner,
                p,
                "Audit only",
                [Capabilities.PropertyRead, Capabilities.AuditRead]
            )
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                reader,
                await access.GetAccessVersionAsync(reader),
                false,
                [new(p, admin.Id, [])]
            )
        ).ShouldSucceed();
        var protectedRole = await RoleAsync(scope, Roles.Owner);
        var mixed = await Append(p, foreign.Id, local.Id);
        var protectedEvent = await Append(p, protectedRole.Id, Guid.NewGuid());
        var outside = await Append(q, foreign.Id, foreign.Id);
        var visible = (await Send(reader, mixed)).ShouldSucceed();
        visible.References.Single(value => value.Id == foreign.Id).Current.ShouldBeNull();
        visible
            .References.Single(value => value.Id == local.Id)
            .Current!.Name.ShouldBe("Local cashier");
        visible.Changes.Single().Before.ShouldBe(foreign.Id.ToString("D"));
        var ownerDetail = (await Send(owner, protectedEvent)).ShouldSucceed();
        ownerDetail.References.ShouldAllBe(value => value.Current == null);
        (await Send(reader, outside)).Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        (
            await access.SetMemberAccessAsync(
                owner,
                p,
                reader,
                await access.GetAccessVersionAsync(reader),
                audit.Id,
                []
            )
        ).ShouldSucceed();
        var masked = (await Send(reader, mixed)).ShouldSucceed();
        masked.References.ShouldBeEmpty();
        masked.Changes.Single().IsRedacted.ShouldBeTrue();
        masked.Changes.Single().Before.ShouldBeNull();
        masked.Changes.Single().After.ShouldBeNull();

        Task<Guid> Append(Guid propertyId, Guid before, Guid after) =>
            HistoricalAuditFixture.AppendAsync(
                db,
                new(
                    AuditActorSnapshot.System,
                    AuditAction.ReplacePropertyAccess,
                    Capabilities.AccessUsersManage,
                    "User",
                    staff,
                    propertyId,
                    null,
                    [new("RoleId", before.ToString("D"), after.ToString("D"))]
                )
            );
    }

    private static async Task<Result<AuditDetailDto>> Send(Guid reader, Guid eventId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        ((TestCurrentUser)scope.ServiceProvider.GetRequiredService<IUser>()).OverrideId = reader;
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetAuditDetailQuery(eventId));
    }

    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Reads { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Reads++;
            return ValueTask.FromResult(result);
        }
    }
}
