using System.Net;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class FloorHierarchyTests : TestBase
{
    [Test]
    public async Task PropertyDeactivationShouldCheckActiveFloorsEvenWithInactiveIntermediateBuilding()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("F-DESCENDANT");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        await TestApp.AddAsync(Floor.Create(property.Id, building.Id, "F", "Active Floor"));
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.Buildings.SingleAsync()).Deactivate();
            await db.SaveChangesAsync();
        }
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/deactivate",
            new { Reason = "Stop", property.Version }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
        (
            await context.AuditEvents.AnyAsync(item =>
                item.Action == AuditAction.DeactivateProperty
                && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
        (
            await context.AuditEvents.SingleAsync(item =>
                item.Action == AuditAction.DeactivateProperty && item.Outcome == AuditOutcome.Denied
            )
        ).ReasonCode.ShouldBe(AuditReasonCode.HierarchyActiveDescendants);
    }

    [Test]
    public async Task ManagerShouldCreateReadUpdateFloorAndPreserveAuthoritativeParentsAndAudit()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("FLOOR-P");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var manager = await TestApp.RunAsUserAsync(
            "floor-manager@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(manager);
        var path = Path(property.Id, building.Id);
        // Parents come from the route only; a body that names them is rejected, not ignored.
        using var withParents = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new
            {
                Code = "f-02",
                Name = "Second",
                PropertyId = Guid.NewGuid(),
                BuildingId = Guid.NewGuid(),
            }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            withParents,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new
            {
                Code = " f-01 ",
                Name = " First ",
                DisplayOrder = 0,
            }
        );
        var floor = await HierarchyTestSupport.ReadAsync<FloorResponse>(
            created,
            HttpStatusCode.Created
        );
        floor.PropertyId.ShouldBe(property.Id);
        floor.BuildingId.ShouldBe(building.Id);
        floor.Code.ShouldBe("f-01");
        floor.DisplayOrder.ShouldBe(0);
        floor.Version.ShouldBeGreaterThan(0u);
        created.Headers.Location!.ToString().ShouldBe($"{path}/{floor.Id}");
        using var detail = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{path}/{floor.Id}"
        );
        (await HierarchyTestSupport.ReadAsync<FloorResponse>(detail)).ShouldBe(floor);
        using var update = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{floor.Id}",
            new
            {
                Name = "Ground",
                DisplayOrder = 3,
                floor.Version,
            }
        );
        var updated = await HierarchyTestSupport.ReadAsync<FloorResponse>(update);
        updated.Name.ShouldBe("Ground");
        updated.DisplayOrder.ShouldBe(3);
        updated.Version.ShouldNotBe(floor.Version);
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{floor.Id}",
            new
            {
                Name = "Ground",
                DisplayOrder = 3,
                floor.Version,
            }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            stale,
            HttpStatusCode.Conflict,
            "concurrency_conflict"
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await context
            .AuditEvents.Where(audit => audit.ResourceId == floor.Id)
            .ToListAsync();
        audits.Count.ShouldBe(3);
        audits.Count(audit => audit.Outcome == AuditOutcome.Succeeded).ShouldBe(2);
        audits
            .Single(audit => audit.Outcome == AuditOutcome.Denied)
            .ReasonCode.ShouldBe(AuditReasonCode.FloorConcurrencyConflict);
        audits.All(audit => audit.PropertyId == property.Id).ShouldBeTrue();
        audits
            .Single(audit =>
                audit.Action == AuditAction.UpdateFloor && audit.Outcome == AuditOutcome.Succeeded
            )
            .ChangesJson.ShouldContain("DisplayOrder");
    }

    [Test]
    public async Task FloorCodeShouldBeUniqueWithinBuildingAndDuplicateRaceShouldHaveOneWinner()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("FLOOR-DUP");
        var first = await HierarchyTestSupport.AddBuildingAsync(property, "B1");
        var second = await HierarchyTestSupport.AddBuildingAsync(property, "B2");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var path = Path(property.Id, first.Id);
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "F", Name = "Floor" }
        );
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var duplicate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = " f ", Name = "Duplicate" }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "duplicate_resource"
        );
        using var other = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Path(property.Id, second.Id),
            new { Code = "f", Name = "Other" }
        );
        other.StatusCode.ShouldBe(HttpStatusCode.Created);
        var results = await Task.WhenAll(
            HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                path,
                new { Code = "RACE", Name = "One" }
            ),
            HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                path,
                new { Code = " race ", Name = "Two" }
            )
        );
        try
        {
            results
                .Select(result => result.StatusCode)
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
            await BuildingHierarchyTests.AssertProblemAsync(
                results.Single(result => result.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict,
                "duplicate_resource"
            );
        }
        finally
        {
            foreach (var result in results)
            {
                result.Dispose();
            }
        }
    }

    [Test]
    public async Task FloorLifecycleShouldBlockActiveDescendantsAndInactiveAncestorsWithMinimizedDenials()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("FLOOR-LIFE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var manager = await TestApp.RunAsUserAsync(
            "floor-lifecycle-manager@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(manager);
        var path = Path(property.Id, building.Id);
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "F", Name = "Floor" }
        );
        var floor = await HierarchyTestSupport.ReadAsync<FloorResponse>(
            created,
            HttpStatusCode.Created
        );
        var buildingPath = $"/api/v1/properties/{property.Id}/buildings/{building.Id}";
        using var blocked = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{buildingPath}/deactivate",
            new { Reason = "Sensitive submitted reason", building.Version }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            blocked,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var deactivated = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{floor.Id}/deactivate",
            new { Reason = " Renovation ", floor.Version }
        );
        var inactive = await HierarchyTestSupport.ReadAsync<FloorResponse>(deactivated);
        inactive.Status.ShouldBe("inactive");
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{floor.Id}/reactivate",
            new { Reason = "Resume", floor.Version }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            stale,
            HttpStatusCode.Conflict,
            "concurrency_conflict"
        );
        using var stopped = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{buildingPath}/deactivate",
            new { Reason = "Stop", building.Version }
        );
        var stoppedBuilding = await HierarchyTestSupport.ReadAsync<BuildingResponse>(stopped);
        using var parentInactive = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{floor.Id}/reactivate",
            new { Reason = "Sensitive submitted reason", inactive.Version }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            parentInactive,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var createUnderInactive = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "NEW", Name = "New" }
        );
        createUnderInactive.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var updatedUnderInactive = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{floor.Id}",
            new { Name = "Blocked", inactive.Version }
        );
        updatedUnderInactive.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var restarted = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{buildingPath}/reactivate",
            new { Reason = "Resume", stoppedBuilding.Version }
        );
        restarted.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var resumed = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{floor.Id}/reactivate",
            new { Reason = "Resume", inactive.Version }
        );
        (await HierarchyTestSupport.ReadAsync<FloorResponse>(resumed)).Status.ShouldBe("active");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await context.AuditEvents.SingleAsync(item =>
            item.ResourceId == floor.Id && item.Action == AuditAction.DeactivateFloor
        );
        audit.BusinessReason.ShouldBe("Renovation");
        audit.ResourceReference.ShouldBe("F");
        audit.PropertyId.ShouldBe(property.Id);
        var denied = await context
            .AuditEvents.Where(item => item.Outcome == AuditOutcome.Denied)
            .ToListAsync();
        denied.All(item => item.BusinessReason == null && item.ChangesJson == "[]").ShouldBeTrue();
        denied.ShouldContain(item => item.ReasonCode == AuditReasonCode.HierarchyActiveDescendants);
    }

    [Test]
    public async Task WrongBranchesMissingBuildingAndOutOfScopeResourcesShouldNotDiscloseExistence()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("F-BRANCH1");
        var second = await HierarchyTestSupport.AddPropertyAsync("F-BRANCH2");
        var building = await HierarchyTestSupport.AddBuildingAsync(first, "B");
        var sibling = await HierarchyTestSupport.AddBuildingAsync(first, "OTHER");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var floor = Floor.Create(first.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        using var wrongProperty = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Path(second.Id, building.Id),
            new { Code = "F", Name = "Wrong" }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            wrongProperty,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
        using var missingBuilding = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            Path(first.Id, Guid.NewGuid())
        );
        missingBuilding.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var noBuilding = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Path(first.Id, Guid.Empty),
            new { Code = "F", Name = "Missing" }
        );
        noBuilding.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var operation in new[] { "detail", "update", "deactivate", "reactivate" })
        {
            var method =
                operation == "detail" ? HttpMethod.Get
                : operation == "update" ? HttpMethod.Put
                : HttpMethod.Post;
            var suffix = operation is "detail" or "update" ? "" : $"/{operation}";
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                method,
                $"{Path(first.Id, sibling.Id)}/{floor.Id}{suffix}",
                operation switch
                {
                    "detail" => null,
                    "update" => new { Name = "Wrong", floor.Version },
                    _ => new { Reason = "Wrong", floor.Version },
                }
            );
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        var cashier = await TestApp.RunAsUserAsync(
            "floor-cashier@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        await HierarchyTestSupport.AssignAsync(owner, cashier, first, Roles.CashierAccountant);
        var cashierToken = await HierarchyTestSupport.TokenAsync(cashier);
        using var read = await HierarchyTestSupport.SendAsync(
            cashierToken,
            HttpMethod.Get,
            $"{Path(first.Id, building.Id)}/{floor.Id}"
        );
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var forbidden = await HierarchyTestSupport.SendAsync(
            cashierToken,
            HttpMethod.Post,
            Path(first.Id, building.Id),
            new { Code = "NEW", Name = "Denied" }
        );
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var outside = await HierarchyTestSupport.SendAsync(
            cashierToken,
            HttpMethod.Get,
            Path(second.Id, building.Id)
        );
        outside.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task FloorSearchStatusAndPagingShouldCountOnlyTheSelectedBranch()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("F-SEARCH");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var other = await HierarchyTestSupport.AddBuildingAsync(property, "OTHER");
        foreach (var code in new[] { "F-02", "F-01" })
        {
            await TestApp.AddAsync(Floor.Create(property.Id, building.Id, code, "Shared name"));
        }
        await TestApp.AddAsync(Floor.Create(property.Id, other.Id, "F-00", "Shared name"));
        var token = await HierarchyTestSupport.TokenAsync(owner);
        using var list = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Path(property.Id, building.Id)}?search=SHARED&status=active&pageSize=1"
        );
        var page = await HierarchyTestSupport.ReadAsync<PageResponse<FloorResponse>>(list);
        page.TotalCount.ShouldBe(2);
        page.Items.Single().Code.ShouldBe("F-01");
        using var second = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Path(property.Id, building.Id)}?pageSize=1&page=2"
        );
        (await HierarchyTestSupport.ReadAsync<PageResponse<FloorResponse>>(second))
            .Items.Single()
            .Code.ShouldBe("F-02");
        using var invalid = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Path(property.Id, building.Id),
            new
            {
                Code = "INVALID",
                Name = "Floor",
                DisplayOrder = -1,
            }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            invalid,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var invalidPage = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Path(property.Id, building.Id)}?page=0"
        );
        invalidPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [TestCase("create")]
    [TestCase("update")]
    [TestCase("deactivate")]
    [TestCase("reactivate")]
    public async Task EveryFloorMutationShouldRollbackAfterDatabaseSaveFailure(string operation)
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("F-ROLLBACK");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Original", 1);
        if (operation == "reactivate")
        {
            floor.Deactivate();
        }
        await TestApp.AddAsync(floor);
        var originalStatus = floor.Status;
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var context = new HierarchyTestSupport.FailAfterSaveContext(
            services.GetRequiredService<IApplicationDbContext>()
        );
        var user = services.GetRequiredService<IUser>();
        var access = services.GetRequiredService<IAccessService>();
        var audit = services.GetRequiredService<IAuditService>();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        Func<Task> action = operation switch
        {
            "create" => async () =>
            {
                await new CreateFloorCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    classifier,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new CreateFloorCommand(property.Id, building.Id, "NEW", "New", null),
                    CancellationToken.None
                );
            },
            "update" => async () =>
            {
                await new UpdateFloorCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new UpdateFloorCommand(
                        property.Id,
                        building.Id,
                        floor.Id,
                        "Changed",
                        2,
                        floor.Version
                    ),
                    CancellationToken.None
                );
            },
            _ => async () =>
            {
                await new SetFloorStatusCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new SetFloorStatusCommand(
                        property.Id,
                        building.Id,
                        floor.Id,
                        operation == "reactivate",
                        "Reason",
                        floor.Version
                    ),
                    CancellationToken.None
                );
            },
        };
        await Should.ThrowAsync<InvalidOperationException>(action);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Floors.SingleAsync();
        persisted.Name.ShouldBe("Original");
        persisted.DisplayOrder.ShouldBe(1);
        persisted.Status.ShouldBe(originalStatus);
        persisted.Version.ShouldBe(floor.Version);
        (
            await db.AuditEvents.AnyAsync(item => item.ResourceType == AuditResourceType.Floor)
        ).ShouldBeFalse();
    }

    internal static string Path(Guid propertyId, Guid buildingId) =>
        $"/api/v1/properties/{propertyId}/buildings/{buildingId}/floors";
}
