using System.Net;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class HierarchyAuthorizationTests : TestBase
{
    [TestCase("buildings")]
    [TestCase("floors")]
    public async Task CustomRoleAndGrantsShouldAuthorizeOnlyTheirOwnPropertyForEveryMutation(
        string resource
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("AUTH-H1");
        var second = await HierarchyTestSupport.AddPropertyAsync("AUTH-H2");
        var outside = await HierarchyTestSupport.AddPropertyAsync("AUTH-H3");
        var firstBuilding = await HierarchyTestSupport.AddBuildingAsync(first, "B");
        var secondBuilding = await HierarchyTestSupport.AddBuildingAsync(second, "B");
        var firstFloor = Floor.Create(first.Id, firstBuilding.Id, "F", "Floor");
        var secondFloor = Floor.Create(second.Id, secondBuilding.Id, "F", "Floor");
        await TestApp.AddAsync(firstFloor);
        await TestApp.AddAsync(secondFloor);
        var staff = await TestApp.RunAsUserAsync(
            "context-hierarchy@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        Guid firstRoleId;
        Guid cashierRoleId;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var access = services.GetRequiredService<IAccessService>();
            var custom = (
                await access.CreatePropertyRoleAsync(
                    owner,
                    first.Id,
                    "HierarchyOperator",
                    [Capabilities.PropertyRead, Capabilities.PropertyManage]
                )
            ).ShouldSucceed();
            firstRoleId = custom.Id;
            var cashierRole = await services
                .GetRequiredService<RoleManager<ApplicationRole>>()
                .FindByNameAsync(Roles.CashierAccountant);
            cashierRole.ShouldNotBeNull();
            cashierRoleId = cashierRole.Id;
            (
                await access.SetUserAccessAsync(
                    owner,
                    staff,
                    await access.GetAccessVersionAsync(staff),
                    false,
                    [new(first.Id, firstRoleId, []), new(second.Id, cashierRoleId, [])]
                )
            ).ShouldSucceed();
            (await access.GetAccessSnapshotAsync(staff)).Capabilities.ShouldBeEmpty();
        }
        var token = await HierarchyTestSupport.TokenAsync(staff);
        var firstPath =
            resource == "buildings"
                ? $"/api/v1/properties/{first.Id}/buildings"
                : FloorHierarchyTests.Path(first.Id, firstBuilding.Id);
        var secondPath =
            resource == "buildings"
                ? $"/api/v1/properties/{second.Id}/buildings"
                : FloorHierarchyTests.Path(second.Id, secondBuilding.Id);
        var targetId = resource == "buildings" ? secondBuilding.Id : secondFloor.Id;
        var version = resource == "buildings" ? secondBuilding.Version : secondFloor.Version;
        using var allowed = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            firstPath,
            new { Code = "CUSTOM", Name = "Allowed" }
        );
        allowed.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var reader = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{secondPath}/{targetId}"
        );
        reader.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var operation in new[] { "create", "update", "deactivate", "reactivate" })
        {
            var method = operation == "update" ? HttpMethod.Put : HttpMethod.Post;
            var suffix =
                operation == "create"
                    ? ""
                    : $"/{targetId}" + (operation == "update" ? "" : $"/{operation}");
            using var denied = await HierarchyTestSupport.SendAsync(
                token,
                method,
                secondPath + suffix,
                operation switch
                {
                    "create" => new { Code = "BORROW", Name = "Forbidden" },
                    "update" => new { Name = "Forbidden", Version = version },
                    _ => (object)new { Reason = "Private reason", Version = version },
                }
            );
            await BuildingHierarchyTests.AssertProblemAsync(
                denied,
                HttpStatusCode.Forbidden,
                "forbidden"
            );
        }
        var outsidePath =
            resource == "buildings"
                ? $"/api/v1/properties/{outside.Id}/buildings"
                : FloorHierarchyTests.Path(outside.Id, secondBuilding.Id);
        foreach (
            var operation in new[] { "detail", "create", "update", "deactivate", "reactivate" }
        )
        {
            var method =
                operation == "detail" ? HttpMethod.Get
                : operation == "update" ? HttpMethod.Put
                : HttpMethod.Post;
            var suffix =
                operation == "create"
                    ? ""
                    : $"/{targetId}" + (operation is "detail" or "update" ? "" : $"/{operation}");
            using var hidden = await HierarchyTestSupport.SendAsync(
                token,
                method,
                outsidePath + suffix,
                operation switch
                {
                    "detail" => null,
                    "create" => new { Code = "OUTSIDE", Name = "Forbidden" },
                    "update" => new { Name = "Forbidden", Version = version },
                    _ => (object)new { Reason = "Private reason", Version = version },
                }
            );
            hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var access = scope.ServiceProvider.GetRequiredService<IAccessService>();
            (
                await access.SetUserAccessAsync(
                    owner,
                    staff,
                    await access.GetAccessVersionAsync(staff),
                    false,
                    [
                        new(first.Id, firstRoleId, []),
                        new(second.Id, cashierRoleId, [Capabilities.PropertyManage]),
                    ]
                )
            ).ShouldSucceed();
        }
        using var granted = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(staff),
            HttpMethod.Post,
            secondPath,
            new { Code = "GRANT", Name = "Granted locally" }
        );
        granted.StatusCode.ShouldBe(HttpStatusCode.Created);
    }
}
