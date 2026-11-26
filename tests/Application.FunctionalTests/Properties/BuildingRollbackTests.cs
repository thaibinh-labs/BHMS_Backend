using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class BuildingRollbackTests : TestBase
{
    [TestCase("create")]
    [TestCase("update")]
    [TestCase("deactivate")]
    [TestCase("reactivate")]
    public async Task EveryBuildingMutationShouldRollbackAfterDatabaseSaveFailure(string operation)
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("B-SAVE-ROLLBACK");
        var building = Building.Create(property.Id, "B", "Original");
        if (operation == "reactivate")
        {
            building.Deactivate();
        }
        await TestApp.AddAsync(building);
        var originalStatus = building.Status;
        IBaseRequest command = operation switch
        {
            "create" => new CreateBuildingCommand(property.Id, "NEW", "New"),
            "update" => new UpdateBuildingCommand(
                property.Id,
                building.Id,
                "Changed",
                building.Version
            ),
            _ => new SetBuildingStatusCommand(
                property.Id,
                building.Id,
                operation == "reactivate",
                "Reason",
                building.Version
            ),
        };
        using (TestDbContext.Use(inner => new HierarchyTestSupport.FailAfterSaveContext(inner)))
        {
            await Should.ThrowAsync<InvalidOperationException>(() => TestApp.SendAsync(command));
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Buildings.SingleAsync();
        persisted.Name.ShouldBe("Original");
        persisted.Status.ShouldBe(originalStatus);
        persisted.Version.ShouldBe(building.Version);
        (
            await db.AuditEvents.AnyAsync(item => item.ResourceType == AuditResourceType.Building)
        ).ShouldBeFalse();
    }
}
