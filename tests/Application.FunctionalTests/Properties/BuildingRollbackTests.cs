using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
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
                await new CreateBuildingCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    classifier,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new CreateBuildingCommand(property.Id, "NEW", "New"),
                    CancellationToken.None
                );
            },
            "update" => async () =>
            {
                await new UpdateBuildingCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new UpdateBuildingCommand(
                        property.Id,
                        building.Id,
                        "Changed",
                        building.Version
                    ),
                    CancellationToken.None
                );
            },
            _ => async () =>
            {
                await new SetBuildingStatusCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    services.GetRequiredService<IMapper>(),
                    new MutationExecutor(context, classifier, audit)
                ).Handle(
                    new SetBuildingStatusCommand(
                        property.Id,
                        building.Id,
                        operation == "reactivate",
                        "Reason",
                        building.Version
                    ),
                    CancellationToken.None
                );
            },
        };
        await Should.ThrowAsync<InvalidOperationException>(action);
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
