using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class BuildingHierarchyTests : TestBase
{
    [Test]
    public async Task ManagerShouldCreateReadUpdateAndAuditWithinAuthoritativeProperty()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("BUILD-P");
        var manager = await TestApp.RunAsUserAsync(
            "building-manager@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(manager);
        var path = $"/api/v1/properties/{property.Id}/buildings";
        using var create = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = " b-01 ", Name = " Block " }
        );
        var building = await HierarchyTestSupport.ReadAsync<BuildingResponse>(
            create,
            HttpStatusCode.Created
        );
        building.PropertyId.ShouldBe(property.Id);
        building.Code.ShouldBe("b-01");
        building.Status.ShouldBe("active");
        building.Version.ShouldBeGreaterThan(0u);
        create.Headers.Location!.ToString().ShouldBe($"{path}/{building.Id}");
        using var detail = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{path}/{building.Id}"
        );
        (await HierarchyTestSupport.ReadAsync<BuildingResponse>(detail)).ShouldBe(building);
        using var update = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{building.Id}",
            new { Name = "Updated", building.Version }
        );
        var updated = await HierarchyTestSupport.ReadAsync<BuildingResponse>(update);
        updated.Name.ShouldBe("Updated");
        updated.Version.ShouldNotBe(building.Version);
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{building.Id}",
            new { Name = "Lost update", building.Version }
        );
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var staleNoOp = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{building.Id}",
            new { Name = updated.Name, building.Version }
        );
        await AssertProblemAsync(staleNoOp, HttpStatusCode.Conflict, "concurrency_conflict");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var events = await context
            .AuditEvents.Where(audit => audit.ResourceId == building.Id)
            .ToListAsync();
        events.Count.ShouldBe(4);
        events.Count(audit => audit.Outcome == AuditOutcome.Succeeded).ShouldBe(2);
        events
            .Count(audit =>
                audit.Outcome == AuditOutcome.Denied
                && audit.ReasonCode == AuditReasonCode.BuildingConcurrencyConflict
            )
            .ShouldBe(2);
        events.All(audit => audit.PropertyId == property.Id).ShouldBeTrue();
        (await context.Buildings.SingleAsync(item => item.Id == building.Id)).Name.ShouldBe(
            "Updated"
        );
    }

    [Test]
    public async Task DuplicatesShouldConflictWithinPropertyAndSucceedAcrossPropertiesIncludingRace()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("DUP-B1");
        var second = await HierarchyTestSupport.AddPropertyAsync("DUP-B2");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var path = $"/api/v1/properties/{first.Id}/buildings";
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "Block", Name = "One" }
        );
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var duplicate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = " block ", Name = "Two" }
        );
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "duplicate_resource");
        using var other = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{second.Id}/buildings",
            new { Code = "BLOCK", Name = "Other" }
        );
        other.StatusCode.ShouldBe(HttpStatusCode.Created);
        var results = await Task.WhenAll(
            HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                path,
                new { Code = "RACE", Name = "Race one" }
            ),
            HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                path,
                new { Code = " race ", Name = "Race two" }
            )
        );
        try
        {
            results
                .Select(result => result.StatusCode)
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
            await AssertProblemAsync(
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
    public async Task LifecycleShouldPreserveReasonVersionAndBlockInactiveParentAndPropertyDeactivation()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("LIFE-B");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var path = $"/api/v1/properties/{property.Id}/buildings";
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "B", Name = "Block" }
        );
        var building = await HierarchyTestSupport.ReadAsync<BuildingResponse>(
            created,
            HttpStatusCode.Created
        );
        using var blocked = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/deactivate",
            new { Reason = "Stop", property.Version }
        );
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var inactiveResponse = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{building.Id}/deactivate",
            new { Reason = " Renovation ", building.Version }
        );
        var inactive = await HierarchyTestSupport.ReadAsync<BuildingResponse>(inactiveResponse);
        inactive.Status.ShouldBe("inactive");
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{building.Id}/reactivate",
            new { Reason = "Resume", building.Version }
        );
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var stopped = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/deactivate",
            new { Reason = "Stop", property.Version }
        );
        stopped.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var parentInactive = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{path}/{building.Id}/reactivate",
            new { Reason = "Resume", inactive.Version }
        );
        await AssertProblemAsync(parentInactive, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var deniedCreate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "NEW", Name = "New" }
        );
        await AssertProblemAsync(deniedCreate, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var deniedUpdate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{path}/{building.Id}",
            new { Name = "Blocked update", inactive.Version }
        );
        await AssertProblemAsync(deniedUpdate, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await context.AuditEvents.SingleAsync(item =>
            item.ResourceId == building.Id && item.Action == AuditAction.DeactivateBuilding
        );
        audit.BusinessReason.ShouldBe("Renovation");
        audit.ResourceReference.ShouldBe("B");
        audit.PropertyId.ShouldBe(property.Id);
        var denied = await context
            .AuditEvents.Where(item =>
                item.ResourceId == building.Id && item.Outcome == AuditOutcome.Denied
            )
            .ToListAsync();
        denied.ShouldNotBeEmpty();
        denied.All(item => item.BusinessReason == null && item.ChangesJson == "[]").ShouldBeTrue();
    }

    [Test]
    public async Task ScopeAndCapabilitiesShouldPreventDisclosureOrPermissionBorrowing()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("SCOPE-B1");
        var outside = await HierarchyTestSupport.AddPropertyAsync("SCOPE-B2");
        var cashier = await TestApp.RunAsUserAsync(
            "building-cashier@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        await HierarchyTestSupport.AssignAsync(owner, cashier, property, Roles.CashierAccountant);
        var token = await HierarchyTestSupport.TokenAsync(cashier);
        using var read = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/buildings"
        );
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var forbidden = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/buildings",
            new { Code = "B", Name = "Block" }
        );
        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "forbidden");
        using var outsideRead = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{outside.Id}/buildings"
        );
        await AssertProblemAsync(outsideRead, HttpStatusCode.NotFound, "resource_not_found");
        using var missing = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Post,
            $"/api/v1/properties/{Guid.NewGuid()}/buildings",
            new { Code = "B", Name = "Block" }
        );
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_not_found");
        await HierarchyTestSupport.AssignAsync(
            owner,
            cashier,
            property,
            Roles.CashierAccountant,
            [BHMS_Backend.Application.Common.Security.Capabilities.PropertyManage]
        );
        using var granted = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(cashier),
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/buildings",
            new { Code = "GRANT", Name = "Granted" }
        );
        granted.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var outsideWrite = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(cashier),
            HttpMethod.Post,
            $"/api/v1/properties/{outside.Id}/buildings",
            new { Code = "GRANT", Name = "Forbidden" }
        );
        outsideWrite.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SearchPagingAndInvalidFieldsShouldRespectTheParentBoundary()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("SEARCH-B");
        var outside = await HierarchyTestSupport.AddPropertyAsync("SEARCH-OTHER");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var path = $"/api/v1/properties/{property.Id}/buildings";
        foreach (var code in new[] { "B-02", "B-01" })
        {
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                path,
                new { Code = code, Name = "Search block" }
            );
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        using var list = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{path}?search=SEARCH&status=active&pageSize=1"
        );
        var page = await HierarchyTestSupport.ReadAsync<PageResponse<BuildingResponse>>(list);
        page.TotalCount.ShouldBe(2);
        page.Items.Single().Code.ShouldBe("B-01");
        using var invalid = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            path,
            new { Code = "", Name = "" }
        );
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation_failed");
        using var invalidPage = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{path}?pageSize=101"
        );
        invalidPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var wrongBranch = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{outside.Id}/buildings/{page.Items.Single().Id}"
        );
        wrongBranch.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task AuditFailureShouldRollbackBuildingWithoutSuccessEvent()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROLLBACK-B");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var handler = new CreateBuildingCommandHandler(
            context,
            services.GetRequiredService<IUser>(),
            services.GetRequiredService<IAccessService>(),
            new RejectingAuditService(),
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            services.GetRequiredService<IMapper>(),
            new MutationExecutor(
                context,
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                new RejectingAuditService()
            )
        );
        await Should.ThrowAsync<InvalidOperationException>(() =>
            handler.Handle(
                new CreateBuildingCommand(property.Id, "FAIL", "Failure"),
                CancellationToken.None
            )
        );
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var check = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await check.Buildings.AnyAsync()).ShouldBeFalse();
        (
            await check.AuditEvents.AnyAsync(item => item.Action == AuditAction.CreateBuilding)
        ).ShouldBeFalse();
    }

    internal static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code
    )
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("code").GetString().ShouldBe(code);
        json.RootElement.GetProperty("status").GetInt32().ShouldBe((int)status);
        json.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    internal sealed class RejectingAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent) =>
            throw new InvalidOperationException("Injected audit failure.");

        public Task WriteDeniedAsync(
            AuditEventDraft auditEvent,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Injected audit failure.");
    }
}
