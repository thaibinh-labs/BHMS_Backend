using System.Net;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class HierarchyAuthorizationTests : TestBase
{
    [TestCase("buildings")]
    [TestCase("floors")]
    public async Task RoleShouldAuthorizeOnlyItsOwnPropertyForEveryMutation(string resource)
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
        const string firstRoleId = Roles.Manager;
        const string cashierRoleId = Roles.CashierAccountant;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var access = services.GetRequiredService<IAccessReader>();
            (
                await access.SetUserAccessAsync(
                    owner,
                    staff,
                    await access.GetAccessVersionAsync(staff),
                    false,
                    [new(first.Id, firstRoleId), new(second.Id, cashierRoleId)]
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
            var method = operation == "create" ? HttpMethod.Post : HttpMethod.Put;
            var suffix =
                operation == "create"
                    ? ""
                    : $"/{targetId}" + (operation == "update" ? "" : "/status");
            using var denied = await HierarchyTestSupport.SendAsync(
                token,
                method,
                secondPath + suffix,
                operation switch
                {
                    "create" => new { Code = "BORROW", Name = "Forbidden" },
                    "update" => new { Name = "Forbidden", Version = version },
                    _ => (object)
                        new
                        {
                            IsActive = operation == "reactivate",
                            Reason = "Private reason",
                            Version = version,
                        },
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
                : operation == "create" ? HttpMethod.Post
                : HttpMethod.Put;
            var suffix =
                operation == "create"
                    ? ""
                    : $"/{targetId}" + (operation is "detail" or "update" ? "" : "/status");
            using var hidden = await HierarchyTestSupport.SendAsync(
                token,
                method,
                outsidePath + suffix,
                operation switch
                {
                    "detail" => null,
                    "create" => new { Code = "OUTSIDE", Name = "Forbidden" },
                    "update" => new { Name = "Forbidden", Version = version },
                    _ => (object)
                        new
                        {
                            IsActive = operation == "reactivate",
                            Reason = "Private reason",
                            Version = version,
                        },
                }
            );
            hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var access = scope.ServiceProvider.GetRequiredService<IAccessReader>();
            (
                await access.SetUserAccessAsync(
                    owner,
                    staff,
                    await access.GetAccessVersionAsync(staff),
                    false,
                    [new(first.Id, firstRoleId), new(second.Id, firstRoleId)]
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
