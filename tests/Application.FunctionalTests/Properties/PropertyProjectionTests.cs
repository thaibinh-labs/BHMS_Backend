using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyProjectionTests : TestBase
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task PostgresProjectionsShouldMatchRuntimeMappings(
        bool inactive,
        bool clearOptionalFields
    )
    {
        var (property, building, floor) = await SeedAsync(inactive, clearOptionalFields);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        var properties = context.Properties.AsNoTracking().Where(value => value.Id == property.Id);

        property.Version.ShouldBeGreaterThan(0u);
        building.Version.ShouldBeGreaterThan(0u);
        floor.Version.ShouldBeGreaterThan(0u);
        (
            await properties.ProjectTo<PropertyDto>(mapper.ConfigurationProvider).SingleAsync()
        ).ShouldBe(mapper.Map<PropertyDto>(property));
        (
            await properties
                .ProjectTo<PropertySummaryDto>(mapper.ConfigurationProvider)
                .SingleAsync()
        ).ShouldBe(mapper.Map<PropertySummaryDto>(property));
        (
            await properties
                .ProjectTo<PropertyStatusDto>(mapper.ConfigurationProvider)
                .SingleAsync()
        ).ShouldBe(mapper.Map<PropertyStatusDto>(property));
        (
            await context
                .Buildings.AsNoTracking()
                .Where(value => value.Id == building.Id)
                .ProjectTo<BuildingDto>(mapper.ConfigurationProvider)
                .SingleAsync()
        ).ShouldBe(mapper.Map<BuildingDto>(building));
        (
            await context
                .Floors.AsNoTracking()
                .Where(value => value.Id == floor.Id)
                .ProjectTo<FloorDto>(mapper.ConfigurationProvider)
                .SingleAsync()
        ).ShouldBe(mapper.Map<FloorDto>(floor));
        context.ChangeTracker.Entries().ShouldBeEmpty();
    }

    [TestCase("properties")]
    [TestCase("buildings")]
    [TestCase("floors")]
    public async Task ProjectedPagesShouldExecuteBoundedSqlWithoutLoadingEntities(string resource)
    {
        var (property, building, _) = await SeedAsync(false, false);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();

        switch (resource)
        {
            case "properties":
                await AssertBoundedProjectionAsync<Property, PropertySummaryDto>(
                    context
                        .Properties.AsNoTracking()
                        .Where(value => value.Id == property.Id)
                        .OrderBy(value => value.Code.NormalizedValue)
                        .ThenBy(value => value.Id)
                        .Skip(1)
                        .Take(1),
                    mapper
                );
                break;
            case "buildings":
                await AssertBoundedProjectionAsync<Building, BuildingDto>(
                    context
                        .Buildings.AsNoTracking()
                        .Where(value => value.PropertyId == property.Id)
                        .OrderBy(value => value.NormalizedCode)
                        .ThenBy(value => value.Id)
                        .Skip(1)
                        .Take(1),
                    mapper
                );
                break;
            default:
                await AssertBoundedProjectionAsync<Floor, FloorDto>(
                    context
                        .Floors.AsNoTracking()
                        .Where(value =>
                            value.PropertyId == property.Id && value.BuildingId == building.Id
                        )
                        .OrderBy(value => value.NormalizedCode)
                        .ThenBy(value => value.Id)
                        .Skip(1)
                        .Take(1),
                    mapper
                );
                break;
        }

        context.ChangeTracker.Entries().ShouldBeEmpty();
    }

    private static async Task AssertBoundedProjectionAsync<TSource, TDestination>(
        IQueryable<TSource> query,
        IMapper mapper
    )
    {
        var projection = query.ProjectTo<TDestination>(mapper.ConfigurationProvider);
        var sql = projection.ToQueryString();
        sql.ShouldContain("WHERE");
        sql.ShouldContain("ORDER BY");
        sql.ShouldContain("LIMIT");
        sql.ShouldContain("OFFSET");
        sql.ShouldNotContain("JOIN");
        sql.ShouldNotContain("\"Created\"");
        sql.ShouldNotContain("\"CreatedBy\"");
        sql.ShouldNotContain("\"LastModified\"");
        sql.ShouldNotContain("\"LastModifiedBy\"");

        // The only scoped row is skipped; execute the inspected query against the real provider.
        (await projection.ToListAsync()).ShouldBeEmpty();
    }

    private static async Task<(Property Property, Building Building, Floor Floor)> SeedAsync(
        bool inactive,
        bool clearOptionalFields
    )
    {
        await TestApp.RunAsOwnerAsync();
        var property = Property.Create("p-Mixed", "Property", "Address", "Description");
        var building = Building.Create(property.Id, "b-Mixed", "Building");
        var floor = Floor.Create(property.Id, building.Id, "f-Mixed", "Floor", 12);
        if (clearOptionalFields)
        {
            property.UpdateDetails("Property", null, null);
            floor.UpdateDetails("Floor", null);
        }
        if (inactive)
        {
            floor.Deactivate();
            building.Deactivate();
            property.Deactivate();
        }
        await TestApp.AddAsync(property);
        await TestApp.AddAsync(building);
        await TestApp.AddAsync(floor);
        return (property, building, floor);
    }
}
