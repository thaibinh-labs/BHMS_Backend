using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PaginationContractTests : TestBase
{
    [TestCase("properties")]
    [TestCase("buildings")]
    [TestCase("floors")]
    [TestCase("users")]
    [TestCase("members")]
    public async Task ListsShouldPreserveScopedTotalsOrderingProjectionAndPagingContract(
        string kind
    )
    {
        var scenario = await SeedAsync(kind);
        var fields = kind switch
        {
            "properties" => new[]
            {
                "id",
                "code",
                "name",
                "address",
                "description",
                "status",
                "version",
            },
            "buildings" => ["id", "propertyId", "code", "name", "status", "version"],
            "floors" =>
            [
                "id",
                "propertyId",
                "buildingId",
                "code",
                "name",
                "displayOrder",
                "status",
                "version",
            ],
            _ => ["id", "displayName", "isActive", "isGlobalOwner"],
        };

        using var defaults = await ReadPageAsync(scenario, "");
        AssertPage(defaults.RootElement, scenario.Ids.Length, 1, 20);
        defaults
            .RootElement.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ShouldBe(scenario.Ids);

        for (var page = 1; page <= scenario.Ids.Length; page++)
        {
            using var document = await ReadPageAsync(scenario, $"&page={page}&pageSize=1");
            var result = document.RootElement;
            AssertPage(result, scenario.Ids.Length, page, 1);
            var item = result.GetProperty("items").EnumerateArray().Single();
            item.EnumerateObject()
                .Select(property => property.Name)
                .ShouldBe(fields, ignoreOrder: true);
            item.GetProperty("id").GetGuid().ShouldBe(scenario.Ids[page - 1]);
            if (kind is "users" or "members")
            {
                item.GetProperty("displayName")
                    .GetString()
                    .ShouldBe($"pagination-account-{page - (kind == "users" ? 1 : 0):D2}@local");
                item.GetProperty("isActive").GetBoolean().ShouldBeTrue();
                item.GetProperty("isGlobalOwner").GetBoolean().ShouldBeFalse();
            }
            else
            {
                item.GetProperty("code").GetString().ShouldBe($"PAGE-{page:D2}");
                item.GetProperty("name").GetString().ShouldBe($"Pagination {page}");
                item.GetProperty("status").GetString().ShouldBe("active");
                item.GetProperty("version").GetUInt32().ShouldBeGreaterThan(0u);
                if (kind == "properties")
                {
                    item.GetProperty("address").GetString().ShouldBe("Synthetic address");
                    item.GetProperty("description").GetString().ShouldBe("Synthetic description");
                }
                else
                {
                    item.GetProperty("propertyId").GetGuid().ShouldBe(scenario.PropertyId);
                    if (kind == "floors")
                    {
                        item.GetProperty("buildingId")
                            .GetGuid()
                            .ShouldBe(scenario.BuildingId!.Value);
                        item.GetProperty("displayOrder").GetInt32().ShouldBe(page);
                    }
                }
            }
        }

        using var beyond = await ReadPageAsync(scenario, "&page=50&pageSize=1");
        AssertPage(beyond.RootElement, scenario.Ids.Length, 50, 1);
        beyond.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0);
        using var empty = await ReadPageAsync(
            scenario with
            {
                Search = "no-pagination-match",
            },
            "&page=2&pageSize=1"
        );
        AssertPage(empty.RootElement, 0, 2, 1);
        empty.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0);

        // This valid offset was rejected by the previous page <= int.MaxValue / pageSize guard.
        using var large = await ReadPageAsync(scenario, "&page=21474837&pageSize=100");
        AssertPage(large.RootElement, scenario.Ids.Length, 21474837, 100);
        large.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0);

        foreach (
            var (parameters, field) in new[]
            {
                ("&page=0", "page"),
                ("&pageSize=0", "pageSize"),
                ("&pageSize=101", "pageSize"),
                ("&page=21474838&pageSize=100", "page"),
            }
        )
        {
            using var invalid = await HierarchyTestSupport.SendAsync(
                scenario.Token,
                HttpMethod.Get,
                Url(scenario, $"search={scenario.Search}{parameters}")
            );
            invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("code").GetString().ShouldBe("validation_failed");
            var expectedField = kind is "users" or "members"
                ? field
                : char.ToUpperInvariant(field[0]) + field[1..];
            problem
                .RootElement.GetProperty("errors")
                .TryGetProperty(expectedField, out _)
                .ShouldBeTrue();
        }
    }

    [Test]
    public async Task AccessListsShouldAuthorizeBeforeValidatingPaging()
    {
        // The properties scenario signs in a Cashier, who has no access administration.
        var scenario = await SeedAsync("properties");
        using var denied = await HierarchyTestSupport.SendAsync(
            scenario.Token,
            HttpMethod.Get,
            "/api/v1/users?page=0&pageSize=101"
        );

        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var problem = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe("forbidden");
    }

    private static string Url(Scenario scenario, string query) =>
        $"{scenario.Path}{(scenario.Path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}{query}";

    private static async Task<JsonDocument> ReadPageAsync(Scenario scenario, string parameters)
    {
        var status = scenario.Path.Contains("/users", StringComparison.Ordinal)
            ? ""
            : "&status=active";
        using var response = await HierarchyTestSupport.SendAsync(
            scenario.Token,
            HttpMethod.Get,
            Url(scenario, $"search={scenario.Search}{status}{parameters}")
        );
        var json = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, json);
        return JsonDocument.Parse(json);
    }

    private static void AssertPage(JsonElement page, int total, int number, int size)
    {
        page.EnumerateObject()
            .Select(property => property.Name)
            .ShouldBe(["items", "totalCount", "page", "pageSize"], ignoreOrder: true);
        page.GetProperty("totalCount").GetInt32().ShouldBe(total);
        page.GetProperty("page").GetInt32().ShouldBe(number);
        page.GetProperty("pageSize").GetInt32().ShouldBe(size);
    }

    private static async Task<Scenario> SeedAsync(string kind)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = Property.Create(
            "PAGE-01",
            "Pagination 1",
            "Synthetic address",
            "Synthetic description"
        );
        var second = Property.Create(
            "PAGE-02",
            "Pagination 2",
            "Synthetic address",
            "Synthetic description"
        );
        var outside = Property.Create("PAGE-00", "Pagination outside");
        await TestApp.AddAsync(first);
        await TestApp.AddAsync(second);
        await TestApp.AddAsync(outside);
        var reader = await TestApp.RunAsUserAsync(
            "pagination-reader@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var role = await scope
            .ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>()
            .FindByNameAsync(Roles.CashierAccountant);
        role.ShouldNotBeNull();
        (
            await access.SetUserAccessAsync(
                owner,
                reader,
                await access.GetAccessVersionAsync(reader),
                false,
                [new(first.Id, role.Name!), new(second.Id, role.Name!)]
            )
        ).ShouldSucceed();

        if (kind is "users" or "members")
        {
            var two = await TestApp.RunAsUserAsync(
                "pagination-account-02@local",
                "Testing1234!",
                []
            );
            var one = await TestApp.RunAsUserAsync(
                "pagination-account-01@local",
                "Testing1234!",
                []
            );
            var zero = await TestApp.RunAsUserAsync(
                "pagination-account-00@local",
                "Testing1234!",
                []
            );
            foreach (var id in new[] { two, one })
            {
                (
                    await access.SetUserAccessAsync(
                        owner,
                        id,
                        await access.GetAccessVersionAsync(id),
                        false,
                        [new(first.Id, role.Name!)]
                    )
                ).ShouldSucceed();
            }
            (
                await access.SetUserAccessAsync(
                    owner,
                    zero,
                    await access.GetAccessVersionAsync(zero),
                    false,
                    [new(second.Id, role.Name!)]
                )
            ).ShouldSucceed();
            return new Scenario(
                kind == "users" ? "/api/v1/users" : $"/api/v1/users?propertyId={first.Id:D}",
                // Only the Owner administers access, globally or at a Property.
                await HierarchyTestSupport.TokenAsync(owner),
                "pagination-account-",
                kind == "users" ? [zero, one, two] : [one, two],
                first.Id
            );
        }

        var token = await HierarchyTestSupport.TokenAsync(reader);
        if (kind == "properties")
        {
            return new Scenario(
                "/api/v1/properties",
                token,
                "PAGE-",
                [first.Id, second.Id],
                first.Id
            );
        }

        var buildingTwo = Building.Create(first.Id, "PAGE-02", "Pagination 2");
        var buildingOne = Building.Create(first.Id, "PAGE-01", "Pagination 1");
        await TestApp.AddAsync(buildingTwo);
        await TestApp.AddAsync(buildingOne);
        await HierarchyTestSupport.AddBuildingAsync(second, "PAGE-00");
        if (kind == "buildings")
        {
            return new Scenario(
                $"/api/v1/properties/{first.Id}/buildings",
                token,
                "PAGE-",
                [buildingOne.Id, buildingTwo.Id],
                first.Id
            );
        }

        var floorTwo = Floor.Create(first.Id, buildingOne.Id, "PAGE-02", "Pagination 2", 2);
        var floorOne = Floor.Create(first.Id, buildingOne.Id, "PAGE-01", "Pagination 1", 1);
        await TestApp.AddAsync(floorTwo);
        await TestApp.AddAsync(floorOne);
        await TestApp.AddAsync(
            Floor.Create(first.Id, buildingTwo.Id, "PAGE-00", "Pagination outside")
        );
        return new Scenario(
            $"/api/v1/properties/{first.Id}/buildings/{buildingOne.Id}/floors",
            token,
            "PAGE-",
            [floorOne.Id, floorTwo.Id],
            first.Id,
            buildingOne.Id
        );
    }

    private sealed record Scenario(
        string Path,
        string Token,
        string Search,
        Guid[] Ids,
        Guid PropertyId,
        Guid? BuildingId = null
    );
}
