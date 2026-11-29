using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class SharedPropertyMutationTests : TestBase
{
    [TestCase("property-create")]
    [TestCase("property-update")]
    [TestCase("property-status")]
    [TestCase("property-reactivate")]
    [TestCase("building-create")]
    [TestCase("building-update")]
    [TestCase("building-status")]
    [TestCase("building-reactivate")]
    [TestCase("floor-create")]
    [TestCase("floor-update")]
    [TestCase("floor-status")]
    [TestCase("floor-reactivate")]
    public async Task SuccessfulResponsesShouldContainTheCommittedVersionAndOneAtomicAudit(
        string operation
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = Property.Create("P", "Property");
        if (operation == "property-reactivate")
        {
            property.Deactivate();
        }
        await TestApp.AddAsync(property);
        Building? building = null;
        Floor? floor = null;
        if (!operation.StartsWith("property", StringComparison.Ordinal))
        {
            building = Building.Create(property.Id, "B", "Building");
            if (operation == "building-reactivate")
            {
                building.Deactivate();
            }
            await TestApp.AddAsync(building);
        }
        if (operation.StartsWith("floor", StringComparison.Ordinal))
        {
            floor = Floor.Create(property.Id, building!.Id, "F", "Floor");
            if (operation == "floor-reactivate")
            {
                floor.Deactivate();
            }
            await TestApp.AddAsync(floor);
        }

        var root =
            operation.StartsWith("property", StringComparison.Ordinal) ? "/api/v1/properties"
            : operation.StartsWith("building", StringComparison.Ordinal)
                ? $"/api/v1/properties/{property.Id}/buildings"
            : $"/api/v1/properties/{property.Id}/buildings/{building!.Id}/floors";
        var id = floor?.Id ?? building?.Id ?? property.Id;
        var version = floor?.Version ?? building?.Version ?? property.Version;
        var create = operation.EndsWith("create", StringComparison.Ordinal);
        var update = operation.EndsWith("update", StringComparison.Ordinal);
        var path =
            create ? root
            : update ? $"{root}/{id}"
            : $"{root}/{id}/status";
        object body =
            create ? new { Code = "NEW", Name = "Created" }
            : update ? new { Name = "Changed", Version = version }
            : new
            {
                IsActive = operation.EndsWith("reactivate", StringComparison.Ordinal),
                Reason = "Lifecycle reason",
                Version = version,
            };
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            create ? HttpMethod.Post : HttpMethod.Put,
            path,
            body
        );

        response.StatusCode.ShouldBe(
            create ? HttpStatusCode.Created : HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync()
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var returnedId = json.RootElement.GetProperty("id").GetGuid();
        var returnedVersion = json.RootElement.GetProperty("version").GetUInt32();
        returnedVersion.ShouldBeGreaterThan(0u);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedVersion =
            operation.StartsWith("property", StringComparison.Ordinal)
                ? await db
                    .Properties.Where(item => item.Id == returnedId)
                    .Select(item => item.Version)
                    .SingleAsync()
            : operation.StartsWith("building", StringComparison.Ordinal)
                ? await db
                    .Buildings.Where(item => item.Id == returnedId)
                    .Select(item => item.Version)
                    .SingleAsync()
            : await db
                .Floors.Where(item => item.Id == returnedId)
                .Select(item => item.Version)
                .SingleAsync();
        returnedVersion.ShouldBe(persistedVersion);
        var audit = await db.AuditEvents.AsNoTracking().SingleAsync();
        audit.ResourceId.ShouldBe(returnedId);
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.PropertyId.ShouldBe(operation == "property-create" ? returnedId : property.Id);
    }

    [TestCase("property", false)]
    [TestCase("property", true)]
    [TestCase("building", false)]
    [TestCase("building", true)]
    [TestCase("floor", false)]
    [TestCase("floor", true)]
    public async Task StaleUpdatesAndLifecycleCommandsShouldAuditOnceWithoutExposingVersions(
        string resource,
        bool lifecycle
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("P");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        var id =
            resource == "property" ? property.Id
            : resource == "building" ? building.Id
            : floor.Id;
        var version =
            resource == "property" ? property.Version
            : resource == "building" ? building.Version
            : floor.Version;
        var path =
            resource == "property" ? $"/api/v1/properties/{id}"
            : resource == "building" ? $"/api/v1/properties/{property.Id}/buildings/{id}"
            : $"/api/v1/properties/{property.Id}/buildings/{building.Id}/floors/{id}";
        object body = lifecycle
            ? new
            {
                IsActive = true,
                Reason = "Never copy this rejected reason",
                Version = version - 1,
            }
            : new
            {
                Name = resource == "property" ? property.Name
                : resource == "building" ? building.Name
                : floor.Name,
                Version = version - 1,
            };
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Put,
            lifecycle ? $"{path}/status" : path,
            body
        );

        response.StatusCode.ShouldBe(
            HttpStatusCode.Conflict,
            await response.Content.ReadAsStringAsync()
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        json.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();
        json.RootElement.TryGetProperty("denialReasonCode", out _).ShouldBeFalse();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var denial = await db.AuditEvents.AsNoTracking().SingleAsync();
        denial.ResourceId.ShouldBe(id);
        denial.PropertyId.ShouldBe(property.Id);
        denial.Outcome.ShouldBe(AuditOutcome.Denied);
        denial.ReasonCode.ShouldBe(
            resource switch
            {
                "property" => AuditReasonCode.PropertyConcurrencyConflict,
                "building" => AuditReasonCode.BuildingConcurrencyConflict,
                _ => AuditReasonCode.FloorConcurrencyConflict,
            }
        );
        denial.ChangesJson.ShouldBe("[]");
        denial.BusinessReason.ShouldBeNull();
        denial.ResourceReference.ShouldBeNull();
        (await db.Properties.AsNoTracking().SingleAsync()).Version.ShouldBe(property.Version);
        (await db.Buildings.AsNoTracking().SingleAsync()).Version.ShouldBe(building.Version);
        (await db.Floors.AsNoTracking().SingleAsync()).Version.ShouldBe(floor.Version);
    }
}
