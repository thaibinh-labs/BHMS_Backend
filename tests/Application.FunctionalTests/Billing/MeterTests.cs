using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class MeterTests : TestBase
{
    private static readonly DateOnly s_today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/meters";

    private sealed record Arranged(
        Guid Owner,
        Property Property,
        string Manager,
        string Cashier,
        Guid Room1,
        Guid Room2
    );

    private static async Task<Arranged> ArrangeAsync(string code, Guid? existingOwner = null)
    {
        var owner = existingOwner ?? await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var cashier = await StaffAsync(
            owner,
            $"{code}-csh@local",
            property,
            Roles.CashierAccountant
        );
        return new Arranged(
            owner,
            property,
            manager,
            cashier,
            await RoomAsync(property.Id, "R101"),
            await RoomAsync(property.Id, "R102")
        );
    }

    private static async Task<Guid> RoomAsync(Guid propertyId, string code)
    {
        var room = Room.Create(
            propertyId,
            null,
            null,
            code,
            "Studio",
            null,
            Money.Create(100),
            2,
            RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        return room.Id;
    }

    private static object NewMeter(
        string code,
        Guid[] rooms,
        string kind = "room",
        string utility = "electricity",
        long value = 100,
        DateOnly? on = null,
        string? serial = null
    ) =>
        new
        {
            code,
            utility,
            kind,
            roomIds = rooms,
            initialReadingDate = on ?? s_today.AddDays(-10),
            initialReadingValue = value,
            serial,
        };

    private static Task<HttpResponseMessage> PostAsync(
        string token,
        Guid propertyId,
        object body
    ) => CreateAsync(token, propertyId, body, route: Route(propertyId));

    private static async Task<(Guid Id, uint Version)> CreatedAsync(
        string token,
        Guid propertyId,
        object body
    )
    {
        using var response = await PostAsync(token, propertyId, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        var json = JsonDocument.Parse(text).RootElement;
        return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());
    }

    private static async Task<JsonElement> DetailAsync(string token, Guid propertyId, Guid id)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Route(propertyId)}/{id:D}"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<JsonElement> SearchAsync(string token, Guid propertyId, object body)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Route(propertyId)}/search",
            body
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static Task<HttpResponseMessage> StatusAsync(
        string token,
        Guid propertyId,
        Guid id,
        bool isActive,
        uint version
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{Route(propertyId)}/{id:D}/status",
            new
            {
                isActive,
                reason = "Đồng hồ hỏng",
                version,
            }
        );

    private static Task<HttpResponseMessage> ReplaceAsync(
        string token,
        Guid propertyId,
        Guid id,
        uint version,
        long finalValue,
        DateOnly? on = null,
        string code = "E-NEW"
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Route(propertyId)}/{id:D}/replace",
            new
            {
                code,
                replacementDate = on ?? s_today,
                finalReadingValue = finalValue,
                initialReadingValue = 0,
                reason = "Thay đồng hồ hỏng",
                version,
            }
        );

    [Test]
    public async Task AManagerShouldCreateAMeterWithItsInitialReadingAndACashierOnlyReads()
    {
        var setup = await ArrangeAsync("MTR-NEW");

        var (id, _) = await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter(" e-101 ", [setup.Room1], serial: "SN-1")
        );

        var detail = await DetailAsync(setup.Cashier, setup.Property.Id, id);
        detail.GetProperty("code").GetString().ShouldBe("e-101");
        detail.GetProperty("utility").GetString().ShouldBe("electricity");
        detail.GetProperty("unit").GetString().ShouldBe("kwh");
        detail.GetProperty("kind").GetString().ShouldBe("room");
        detail.GetProperty("status").GetString().ShouldBe("active");
        detail.GetProperty("rooms")[0].GetProperty("roomCode").GetString().ShouldBe("R101");
        var reading = detail.GetProperty("readings").EnumerateArray().ShouldHaveSingleItem();
        reading.GetProperty("context").GetString().ShouldBe("initial");
        reading.GetProperty("value").GetInt64().ShouldBe(100);
        reading.GetProperty("status").GetString().ShouldBe("official");
        using (
            var denied = await PostAsync(
                setup.Cashier,
                setup.Property.Id,
                NewMeter("W-1", [setup.Room1], utility: "water")
            )
        )
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateMeter && item.Outcome == AuditOutcome.Succeeded
        );
        audit.ResourceId.ShouldBe(id);
        audit.ChangesJson.ShouldContain("electricity");
    }

    [Test]
    public async Task CoverageShouldFitTheKindStayInThePropertyAndAllowOneActiveMeterPerKind()
    {
        var setup = await ArrangeAsync("MTR-COV");
        var other = await HierarchyTestSupport.AddPropertyAsync("MTR-COV-X");
        var foreignRoom = await RoomAsync(other.Id, "X1");

        foreach (
            var body in new[]
            {
                NewMeter("M-1", [setup.Room1], kind: "master"),
                NewMeter("R-1", [setup.Room1, setup.Room2]),
                NewMeter("R-2", [foreignRoom]),
                NewMeter("R-3", [setup.Room1], on: s_today.AddDays(1)),
            }
        )
        {
            using var response = await PostAsync(setup.Manager, setup.Property.Id, body);
            await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        }

        await CreatedAsync(setup.Manager, setup.Property.Id, NewMeter("E-1", [setup.Room1]));
        using (
            var second = await PostAsync(
                setup.Manager,
                setup.Property.Id,
                NewMeter("E-2", [setup.Room1])
            )
        )
        {
            await ProblemAsync(second, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("W-1", [setup.Room1], utility: "water")
        );
        await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("M-1", [setup.Room1, setup.Room2], kind: "master")
        );
        using (
            var master = await PostAsync(
                setup.Manager,
                setup.Property.Id,
                NewMeter("M-2", [setup.Room2, setup.Room1], kind: "master")
            )
        )
        {
            await ProblemAsync(master, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        using var duplicate = await PostAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("e-1", [setup.Room2])
        );
        await ProblemAsync(duplicate, HttpStatusCode.Conflict, "duplicate_resource");
    }

    [Test]
    public async Task AStoppedMeterShouldNotResumeOnceAnotherMeterTookItsRoom()
    {
        var setup = await ArrangeAsync("MTR-STS");
        var (old, version) = await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("E-1", [setup.Room1])
        );

        using (var stop = await StatusAsync(setup.Manager, setup.Property.Id, old, false, version))
        {
            var text = await stop.Content.ReadAsStringAsync();
            stop.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var json = JsonDocument.Parse(text).RootElement;
            json.GetProperty("status").GetString().ShouldBe("inactive");
            version = json.GetProperty("version").GetUInt32();
        }
        await CreatedAsync(setup.Manager, setup.Property.Id, NewMeter("E-2", [setup.Room1]));

        using var resume = await StatusAsync(setup.Manager, setup.Property.Id, old, true, version);
        await ProblemAsync(resume, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var stale = await StatusAsync(
            setup.Manager,
            setup.Property.Id,
            old,
            false,
            version + 5
        );
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
    }

    [Test]
    public async Task ReplaceShouldCloseTheOldMeterAndLinkBothWays()
    {
        var setup = await ArrangeAsync("MTR-RPL");
        var (old, version) = await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("M-1", [setup.Room1, setup.Room2], kind: "master", value: 500)
        );

        using (var below = await ReplaceAsync(setup.Manager, setup.Property.Id, old, version, 499))
        {
            await ProblemAsync(below, HttpStatusCode.BadRequest, "validation_failed");
        }
        using (
            var early = await ReplaceAsync(
                setup.Manager,
                setup.Property.Id,
                old,
                version,
                600,
                s_today.AddDays(-11)
            )
        )
        {
            await ProblemAsync(early, HttpStatusCode.BadRequest, "validation_failed");
        }
        Guid replacement;
        using (
            var replaced = await ReplaceAsync(setup.Manager, setup.Property.Id, old, version, 620)
        )
        {
            var text = await replaced.Content.ReadAsStringAsync();
            replaced.StatusCode.ShouldBe(HttpStatusCode.Created, text);
            replacement = JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
        }

        var oldDetail = await DetailAsync(setup.Cashier, setup.Property.Id, old);
        oldDetail.GetProperty("status").GetString().ShouldBe("replaced");
        oldDetail.GetProperty("replacedByMeterId").GetGuid().ShouldBe(replacement);
        var last = oldDetail.GetProperty("readings").EnumerateArray().Last();
        last.GetProperty("context").GetString().ShouldBe("replacement_out");
        last.GetProperty("value").GetInt64().ShouldBe(620);
        var newDetail = await DetailAsync(setup.Cashier, setup.Property.Id, replacement);
        newDetail.GetProperty("status").GetString().ShouldBe("active");
        newDetail.GetProperty("kind").GetString().ShouldBe("master");
        newDetail.GetProperty("replacesMeterId").GetGuid().ShouldBe(old);
        newDetail.GetProperty("rooms").GetArrayLength().ShouldBe(2);
        newDetail
            .GetProperty("readings")
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .GetProperty("context")
            .GetString()
            .ShouldBe("replacement_in");

        oldDetail = await DetailAsync(setup.Manager, setup.Property.Id, old);
        using var again = await StatusAsync(
            setup.Manager,
            setup.Property.Id,
            old,
            true,
            oldDetail.GetProperty("version").GetUInt32()
        );
        await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.ReplaceMeter && item.Outcome == AuditOutcome.Succeeded
        );
        audit.ResourceId.ShouldBe(old);
        audit.ChangesJson.ShouldContain("replaced");
    }

    [Test]
    public async Task UpdateShouldChangeTheDetailsAndKeepTheVersionWhenNothingChanged()
    {
        var setup = await ArrangeAsync("MTR-UPD");
        var (id, version) = await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("E-1", [setup.Room1])
        );

        uint updated;
        using (
            var response = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Put,
                $"{Route(setup.Property.Id)}/{id:D}",
                new
                {
                    code = "E-9",
                    serial = "SN-9",
                    note = "Cầu thang",
                    version,
                }
            )
        )
        {
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            updated = JsonDocument.Parse(text).RootElement.GetProperty("version").GetUInt32();
            updated.ShouldNotBe(version);
        }
        using (
            var same = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Put,
                $"{Route(setup.Property.Id)}/{id:D}",
                new
                {
                    code = "E-9",
                    serial = "SN-9",
                    note = "Cầu thang",
                    version = updated,
                }
            )
        )
        {
            var text = await same.Content.ReadAsStringAsync();
            same.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            JsonDocument
                .Parse(text)
                .RootElement.GetProperty("version")
                .GetUInt32()
                .ShouldBe(updated);
        }
        var detail = await DetailAsync(setup.Manager, setup.Property.Id, id);
        detail.GetProperty("code").GetString().ShouldBe("E-9");
        detail.GetProperty("serial").GetString().ShouldBe("SN-9");
        detail.GetProperty("note").GetString().ShouldBe("Cầu thang");
    }

    [Test]
    public async Task SearchShouldApplyThePropertyScopeBeforeFiltersAndCounts()
    {
        var setup = await ArrangeAsync("MTR-SRC");
        var other = await ArrangeAsync("MTR-SRC-X", setup.Owner);
        await CreatedAsync(setup.Manager, setup.Property.Id, NewMeter("E-1", [setup.Room1]));
        await CreatedAsync(
            setup.Manager,
            setup.Property.Id,
            NewMeter("W-1", [setup.Room1], utility: "water", value: 7)
        );
        await CreatedAsync(setup.Manager, setup.Property.Id, NewMeter("E-2", [setup.Room2]));
        await CreatedAsync(other.Manager, other.Property.Id, NewMeter("E-1", [other.Room1]));

        var all = await SearchAsync(setup.Cashier, setup.Property.Id, new { });
        all.GetProperty("totalCount").GetInt32().ShouldBe(3);
        var byRoom = await SearchAsync(
            setup.Cashier,
            setup.Property.Id,
            new { roomId = setup.Room1 }
        );
        byRoom.GetProperty("totalCount").GetInt32().ShouldBe(2);
        var water = await SearchAsync(
            setup.Cashier,
            setup.Property.Id,
            new { roomId = setup.Room1, utility = "water" }
        );
        var row = water.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        row.GetProperty("code").GetString().ShouldBe("W-1");
        row.GetProperty("unit").GetString().ShouldBe("m3");
        row.GetProperty("latestReadingValue").GetInt64().ShouldBe(7);
        row.GetProperty("rooms")[0].GetProperty("roomCode").GetString().ShouldBe("R101");
        var code = await SearchAsync(setup.Cashier, setup.Property.Id, new { code = "e-" });
        code.GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var foreign = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Route(other.Property.Id)}/search",
            new { }
        );
        (await ProblemAsync(foreign, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
    }
}
