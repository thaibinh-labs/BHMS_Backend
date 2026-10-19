using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyResultTransactionTests : TestBase
{
    [TestCase("property")]
    [TestCase("building")]
    [TestCase("floor")]
    public async Task ReturnedConcurrencyAfterIntermediateSaveShouldRollbackAndLeaveContextReusable(
        string resource
    )
    {
        await TestApp.RunAsOwnerAsync();
        var (property, building, floor) = await SeedAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var context = new HierarchyTestSupport.FailAfterSaveContext(
            db,
            new DbUpdateConcurrencyException("Injected after real save.")
        );
        var user = services.GetRequiredService<IUser>();
        var access = services.GetRequiredService<IAccessService>();
        var audit = services.GetRequiredService<IAuditService>();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        var mapper = services.GetRequiredService<IMapper>();
        IApplicationResult result = resource switch
        {
            "property" => await new UpdatePropertyCommandHandler(
                context,
                user,
                access,
                services.GetRequiredService<IPropertyScopeResolver>(),
                audit,
                classifier,
                mapper
            ).Handle(
                new UpdatePropertyCommand(property.Id, "Changed", null, null, property.Version),
                CancellationToken.None
            ),
            "building" => await new UpdateBuildingCommandHandler(
                context,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new UpdateBuildingCommand(property.Id, building.Id, "Changed", building.Version),
                CancellationToken.None
            ),
            _ => await new UpdateFloorCommandHandler(
                context,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new UpdateFloorCommand(
                    property.Id,
                    building.Id,
                    floor.Id,
                    "Changed",
                    7,
                    floor.Version
                ),
                CancellationToken.None
            ),
        };

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        var originalVersion =
            resource == "property" ? property.Version
            : resource == "building" ? building.Version
            : floor.Version;
        result.Error.CurrentVersion.ShouldBe(
            originalVersion.ToString(CultureInfo.InvariantCulture)
        );
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.SaveChangesAsync()).ShouldBe(0);
        (await db.Properties.AsNoTracking().SingleAsync()).Name.ShouldBe("Property");
        (await db.Buildings.AsNoTracking().SingleAsync()).Name.ShouldBe("Building");
        (await db.Floors.AsNoTracking().SingleAsync()).Name.ShouldBe("Floor");
        (await db.AuditEvents.AnyAsync(item => item.PropertyId == property.Id)).ShouldBeFalse();
    }

    [TestCase("property")]
    [TestCase("building")]
    [TestCase("floor")]
    public async Task ReturnedDuplicateShouldDiscardAddedEntityAndSuccessAudit(string resource)
    {
        await TestApp.RunAsOwnerAsync();
        var (property, building, _) = await SeedAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var user = services.GetRequiredService<IUser>();
        var access = services.GetRequiredService<IAccessService>();
        var audit = services.GetRequiredService<IAuditService>();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        var mapper = services.GetRequiredService<IMapper>();
        IApplicationResult result = resource switch
        {
            "property" => await new CreatePropertyCommandHandler(
                db,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new CreatePropertyCommand(" p ", "Duplicate", null, null),
                CancellationToken.None
            ),
            "building" => await new CreateBuildingCommandHandler(
                db,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new CreateBuildingCommand(property.Id, " b ", "Duplicate"),
                CancellationToken.None
            ),
            _ => await new CreateFloorCommandHandler(
                db,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new CreateFloorCommand(property.Id, building.Id, " f ", "Duplicate", null),
                CancellationToken.None
            ),
        };

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Duplicate);
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.SaveChangesAsync()).ShouldBe(0);
        (await db.Properties.CountAsync()).ShouldBe(1);
        (await db.Buildings.CountAsync()).ShouldBe(1);
        (await db.Floors.CountAsync()).ShouldBe(1);
        (await db.AuditEvents.AnyAsync(item => item.PropertyId == property.Id)).ShouldBeFalse();
    }

    [TestCase("property")]
    [TestCase("building")]
    [TestCase("floor")]
    public async Task ReturnedLifecycleRejectionShouldPersistOneIndependentDenial(string resource)
    {
        await TestApp.RunAsOwnerAsync();
        var (property, building, floor) = await SeedAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var user = services.GetRequiredService<IUser>();
        var access = services.GetRequiredService<IAccessService>();
        var audit = services.GetRequiredService<IAuditService>();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        var mapper = services.GetRequiredService<IMapper>();
        IApplicationResult result = resource switch
        {
            "property" => await new SetPropertyStatusCommandHandler(
                db,
                user,
                access,
                services.GetRequiredService<IPropertyScopeResolver>(),
                audit,
                classifier,
                mapper
            ).Handle(
                new SetPropertyStatusCommand(property.Id, true, "Reason", property.Version),
                CancellationToken.None
            ),
            "building" => await new SetBuildingStatusCommandHandler(
                db,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new SetBuildingStatusCommand(
                    property.Id,
                    building.Id,
                    true,
                    "Reason",
                    building.Version
                ),
                CancellationToken.None
            ),
            _ => await new SetFloorStatusCommandHandler(
                db,
                user,
                access,
                audit,
                classifier,
                mapper
            ).Handle(
                new SetFloorStatusCommand(
                    property.Id,
                    building.Id,
                    floor.Id,
                    true,
                    "Reason",
                    floor.Version
                ),
                CancellationToken.None
            ),
        };

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        result.Error.DenialReasonCode.ShouldNotBeNullOrWhiteSpace();
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.SaveChangesAsync()).ShouldBe(0);
        var denial = await db
            .AuditEvents.AsNoTracking()
            .SingleAsync(item => item.PropertyId == property.Id);
        denial.Outcome.ShouldBe(AuditOutcome.Denied);
        denial.ReasonCode.ShouldBe(result.Error.DenialReasonCode);
        (await db.Properties.AsNoTracking().SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
        (await db.Buildings.AsNoTracking().SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
        (await db.Floors.AsNoTracking().SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
    }

    [Test]
    public async Task StaleNoOpPropertyUpdateShouldReturnConcurrencyWithoutWritingAudit()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("NO-OP");
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Put,
            $"/api/v1/properties/{property.Id:D}",
            new
            {
                property.Name,
                property.Address,
                property.Description,
                Version = property.Version - 1,
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        problem["code"]!.GetValue<string>().ShouldBe("concurrency_conflict");
        problem["currentVersion"]!
            .GetValue<string>()
            .ShouldBe(property.Version.ToString(CultureInfo.InvariantCulture));
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Properties.AsNoTracking().SingleAsync()).Version.ShouldBe(property.Version);
        (await db.AuditEvents.AnyAsync(item => item.PropertyId == property.Id)).ShouldBeFalse();
    }

    private static async Task<(Property, Building, Floor)> SeedAsync()
    {
        var property = Property.Create("P", "Property");
        var building = Building.Create(property.Id, "B", "Building");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(property);
        await TestApp.AddAsync(building);
        await TestApp.AddAsync(floor);
        return (property, building, floor);
    }
}
