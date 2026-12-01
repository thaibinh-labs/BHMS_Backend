using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class ServicePolicyTests : TestBase
{
    private sealed record Arranged(Guid PropertyId, string Manager, string Cashier);

    private static async Task<Arranged> ArrangeAsync(string code)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        return new Arranged(
            property.Id,
            await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager),
            await StaffAsync(owner, $"{code}-csh@local", property, Roles.CashierAccountant)
        );
    }

    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/services";

    private static async Task<JsonElement> OkAsync(
        HttpResponseMessage response,
        HttpStatusCode status
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static Task<HttpResponseMessage> NewServiceAsync(
        string token,
        Guid propertyId,
        string code,
        string category,
        string timing = "arrears"
    ) =>
        CreateAsync(
            token,
            propertyId,
            new
            {
                code,
                name = $"Dịch vụ {code}",
                category,
                seriesName = "Giá chung",
                timing,
            },
            route: Route(propertyId)
        );

    private static async Task<JsonElement> ListAsync(string token, Guid propertyId)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            Route(propertyId)
        );
        return await OkAsync(response, HttpStatusCode.OK);
    }

    private static JsonElement ServiceOf(JsonElement list, string code) =>
        list.EnumerateArray().Single(service => service.GetProperty("code").GetString() == code);

    private static Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        Guid propertyId,
        string path,
        object body
    ) => HierarchyTestSupport.SendAsync(token, method, Route(propertyId) + path, body);

    [Test]
    public async Task AServiceShouldStartWithItsDefaultSeriesAndAllowOneElectricityService()
    {
        var setup = await ArrangeAsync("SVC-NEW");

        using (
            var created = await NewServiceAsync(
                setup.Manager,
                setup.PropertyId,
                "DIEN",
                "electricity"
            )
        )
        {
            await OkAsync(created, HttpStatusCode.Created);
        }
        using (
            var second = await NewServiceAsync(
                setup.Manager,
                setup.PropertyId,
                "DIEN2",
                "electricity"
            )
        )
        {
            await ProblemAsync(second, HttpStatusCode.Conflict, "duplicate_resource");
        }
        using (
            var other = await NewServiceAsync(
                setup.Manager,
                setup.PropertyId,
                "NET",
                "other",
                "prepaid"
            )
        )
        {
            await OkAsync(other, HttpStatusCode.Created);
        }
        using (var trash = await NewServiceAsync(setup.Manager, setup.PropertyId, "RAC", "other"))
        {
            await OkAsync(trash, HttpStatusCode.Created);
        }
        using (var denied = await NewServiceAsync(setup.Cashier, setup.PropertyId, "NUOC", "water"))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var list = await ListAsync(setup.Cashier, setup.PropertyId);
        list.GetArrayLength().ShouldBe(3);
        var electricity = ServiceOf(list, "DIEN");
        electricity.GetProperty("category").GetString().ShouldBe("electricity");
        var series = electricity.GetProperty("series").EnumerateArray().ShouldHaveSingleItem();
        series.GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        series.GetProperty("timing").GetString().ShouldBe("arrears");
        series.GetProperty("versions").GetArrayLength().ShouldBe(0);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.CreateService && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(3);
    }

    [Test]
    public async Task AServiceShouldStartWithItsFirstPriceAlreadyApplying()
    {
        var setup = await ArrangeAsync("SVC-PRICE");
        static object Body(string code, string category, object initialPrice) =>
            new
            {
                code,
                name = $"Dịch vụ {code}",
                category,
                seriesName = "Giá chung",
                timing = "arrears",
                initialPrice,
            };

        using (
            var created = await CreateAsync(
                setup.Manager,
                setup.PropertyId,
                Body(
                    "NUOC",
                    "water",
                    new
                    {
                        startMonth = "2026-11",
                        method = "metered_room",
                        unitPrice = 20000,
                    }
                ),
                route: Route(setup.PropertyId)
            )
        )
        {
            await OkAsync(created, HttpStatusCode.Created);
        }
        foreach (
            var (code, price) in new (string, object)[]
            {
                // Stopping a service as its first price, a method the service cannot use, and a
                // price the method does not take are refused, and nothing is created.
                ("STOP", new { startMonth = "2026-11", method = "not_applicable" }),
                (
                    "METER",
                    new
                    {
                        startMonth = "2026-11",
                        method = "metered_room",
                        unitPrice = 1,
                    }
                ),
                (
                    "FIXED",
                    new
                    {
                        startMonth = "2026-11",
                        method = "fixed_per_room",
                        unitPrice = 1,
                    }
                ),
            }
        )
        {
            using var refused = await CreateAsync(
                setup.Manager,
                setup.PropertyId,
                Body(code, "other", price),
                route: Route(setup.PropertyId)
            );
            await ProblemAsync(refused, HttpStatusCode.BadRequest, "validation_failed");
        }

        var list = await ListAsync(setup.Cashier, setup.PropertyId);
        var version = ServiceOf(list, "NUOC")
            .GetProperty("series")
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .GetProperty("versions")
            .EnumerateArray()
            .ShouldHaveSingleItem();
        version.GetProperty("status").GetString().ShouldBe("active");
        version.GetProperty("startMonth").GetString().ShouldBe("2026-11");
        version.GetProperty("unitPrice").GetInt64().ShouldBe(20000);
        list.GetArrayLength().ShouldBe(1);
    }

    [Test]
    public async Task VersionsShouldFitTheServiceAndNeverShareAnActiveStartMonth()
    {
        var setup = await ArrangeAsync("SVC-VER");
        using (
            var created = await NewServiceAsync(
                setup.Manager,
                setup.PropertyId,
                "DIEN",
                "electricity"
            )
        )
        {
            await OkAsync(created, HttpStatusCode.Created);
        }
        var service = ServiceOf(await ListAsync(setup.Manager, setup.PropertyId), "DIEN");
        var serviceId = service.GetProperty("id").GetGuid();
        var seriesId = service.GetProperty("series")[0].GetProperty("id").GetGuid();
        var versions = $"/{serviceId:D}/series/{seriesId:D}/versions";

        foreach (
            var body in new object[]
            {
                new
                {
                    startMonth = "2026-12",
                    method = "quantity",
                    unitPrice = 1,
                },
                new { startMonth = "2026-12", method = "metered_room" },
                new
                {
                    startMonth = "2026-12",
                    method = "fixed_per_room",
                    unitPrice = 5,
                },
                new { startMonth = "2026-13", method = "included" },
            }
        )
        {
            using var refused = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                versions,
                body
            );
            await ProblemAsync(refused, HttpStatusCode.BadRequest, "validation_failed");
        }

        var first = await VersionAsync(
            setup,
            versions,
            new
            {
                startMonth = "2026-12",
                method = "metered_room",
                unitPrice = 3500,
            }
        );
        var firstVersion = await PublishAsync(setup, serviceId, first.Id, first.Version);
        var second = await VersionAsync(
            setup,
            versions,
            new
            {
                startMonth = "2026-12",
                method = "metered_room",
                unitPrice = 3800,
            }
        );
        using (
            var clash = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                $"/{serviceId:D}/versions/{second.Id:D}/publish",
                new { version = second.Version }
            )
        )
        {
            await ProblemAsync(clash, HttpStatusCode.Conflict, "lifecycle_conflict");
        }

        using (
            var noReason = await SendAsync(
                setup.Manager,
                HttpMethod.Put,
                setup.PropertyId,
                $"/{serviceId:D}/versions/{first.Id:D}",
                new
                {
                    startMonth = "2026-12",
                    method = "metered_room",
                    unitPrice = 3600,
                    version = firstVersion,
                }
            )
        )
        {
            await ProblemAsync(noReason, HttpStatusCode.BadRequest, "validation_failed");
        }
        uint changed;
        using (
            var update = await SendAsync(
                setup.Manager,
                HttpMethod.Put,
                setup.PropertyId,
                $"/{serviceId:D}/versions/{first.Id:D}",
                new
                {
                    startMonth = "2026-12",
                    method = "metered_room",
                    unitPrice = 3600,
                    version = firstVersion,
                    reason = "Điều chỉnh giá",
                }
            )
        )
        {
            changed = (await OkAsync(update, HttpStatusCode.OK)).GetProperty("version").GetUInt32();
        }
        using (
            var cancel = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                $"/{serviceId:D}/versions/{first.Id:D}/cancel",
                new { reason = "Nhập nhầm", version = changed }
            )
        )
        {
            await OkAsync(cancel, HttpStatusCode.OK);
        }
        await PublishAsync(setup, serviceId, second.Id, second.Version);

        var listed = ServiceOf(await ListAsync(setup.Cashier, setup.PropertyId), "DIEN")
            .GetProperty("series")[0]
            .GetProperty("versions")
            .EnumerateArray()
            .ToArray();
        listed.Length.ShouldBe(2);
        listed
            .Single(item => item.GetProperty("id").GetGuid() == first.Id)
            .GetProperty("status")
            .GetString()
            .ShouldBe("cancelled");
        var active = listed.Single(item => item.GetProperty("id").GetGuid() == second.Id);
        active.GetProperty("status").GetString().ShouldBe("active");
        active.GetProperty("startMonth").GetString().ShouldBe("2026-12");
        active.GetProperty("unitPrice").GetInt64().ShouldBe(3800);
    }

    [Test]
    public async Task APrepaidSeriesShouldTakeOnlyFixedAmountsAndTheDefaultShouldMove()
    {
        var setup = await ArrangeAsync("SVC-PRE");
        using (var created = await NewServiceAsync(setup.Manager, setup.PropertyId, "NET", "other"))
        {
            await OkAsync(created, HttpStatusCode.Created);
        }
        var serviceId = ServiceOf(await ListAsync(setup.Manager, setup.PropertyId), "NET")
            .GetProperty("id")
            .GetGuid();
        Guid prepaidId;
        using (
            var series = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                $"/{serviceId:D}/series",
                new { name = "Thu trước", timing = "prepaid" }
            )
        )
        {
            prepaidId = (await OkAsync(series, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        var versions = $"/{serviceId:D}/series/{prepaidId:D}/versions";
        using (
            var quantity = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                versions,
                new
                {
                    startMonth = "2026-12",
                    method = "quantity",
                    unitPrice = 10_000,
                }
            )
        )
        {
            await ProblemAsync(quantity, HttpStatusCode.BadRequest, "validation_failed");
        }
        await VersionAsync(
            setup,
            versions,
            new
            {
                startMonth = "2026-12",
                method = "fixed_per_room",
                fixedAmount = 100_000,
            }
        );

        var service = ServiceOf(await ListAsync(setup.Manager, setup.PropertyId), "NET");
        var prepaid = service
            .GetProperty("series")
            .EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == prepaidId);
        using (
            var makeDefault = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup.PropertyId,
                $"/{serviceId:D}/series/{prepaidId:D}/default",
                new { version = prepaid.GetProperty("version").GetUInt32() }
            )
        )
        {
            await OkAsync(makeDefault, HttpStatusCode.OK);
        }
        var defaults = ServiceOf(await ListAsync(setup.Manager, setup.PropertyId), "NET")
            .GetProperty("series")
            .EnumerateArray()
            .Where(item => item.GetProperty("isDefault").GetBoolean())
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray();
        defaults.ShouldBe([prepaidId]);
    }

    private static async Task<(Guid Id, uint Version)> VersionAsync(
        Arranged setup,
        string path,
        object body
    )
    {
        using var response = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.PropertyId,
            path,
            body
        );
        var json = await OkAsync(response, HttpStatusCode.Created);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());
    }

    private static async Task<uint> PublishAsync(
        Arranged setup,
        Guid serviceId,
        Guid versionId,
        uint version
    )
    {
        using var response = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.PropertyId,
            $"/{serviceId:D}/versions/{versionId:D}/publish",
            new { version }
        );
        return (await OkAsync(response, HttpStatusCode.OK)).GetProperty("version").GetUInt32();
    }
}
