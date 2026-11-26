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
        var access = services.GetRequiredService<IAccessReader>();
        var role = await RoleAsync(scope, Roles.CashierAccountant);
        var other = await RoleAsync(scope, Roles.Manager);
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [new(p, role.Id, [])]
            )
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [new(p, role.Id, []), new(q, other.Id, [])]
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
            .ShouldBe(role.DisplayName ?? role.Name);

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
