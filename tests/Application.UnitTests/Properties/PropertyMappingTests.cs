using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Mapping;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Mapping;
using BHMS_Backend.Application.Properties.Mapping;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Domain.Properties;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class PropertyMappingTests
{
    private IMapper _mapper = null!;

    [OneTimeSetUp]
    public void SetUpMapper()
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddMaps(typeof(PropertyMappingProfile).Assembly);
            },
            NullLoggerFactory.Instance
        );
        configuration.AssertConfigurationIsValid();
        _mapper = configuration.CreateMapper();
    }

    [TestCase(typeof(PropertyMappingProfile))]
    [TestCase(typeof(BuildingMappingProfile))]
    [TestCase(typeof(FloorMappingProfile))]
    public void EachProfileShouldValidateIndependently(Type profileType)
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddProfile(profileType);
            },
            NullLoggerFactory.Instance
        );

        Should.NotThrow(configuration.AssertConfigurationIsValid);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PropertyResponsesShouldPreserveCanonicalValuesAndClearedFields(
        bool inactive,
        bool clearOptionalFields
    )
    {
        var property = Property.Create(" p-Mixed ", " Original ", " Address ", " Description ");
        property.UpdateDetails(
            " Updated ",
            clearOptionalFields ? null : " Address ",
            clearOptionalFields ? null : " Description "
        );
        if (inactive)
        {
            property.Deactivate();
        }
        const uint version = uint.MaxValue;
        SetStoredValue(property, nameof(Property.Version), version);
        var status = inactive ? "inactive" : "active";
        var address = clearOptionalFields ? null : "Address";
        var description = clearOptionalFields ? null : "Description";

        _mapper
            .Map<PropertyDto>(property)
            .ShouldBe(
                new PropertyDto(
                    property.Id,
                    "p-Mixed",
                    "Updated",
                    address,
                    description,
                    status,
                    version
                )
            );
        _mapper
            .Map<PropertySummaryDto>(property)
            .ShouldBe(
                new PropertySummaryDto(
                    property.Id,
                    "p-Mixed",
                    "Updated",
                    address,
                    description,
                    status,
                    version
                )
            );
        _mapper
            .Map<PropertyStatusDto>(property)
            .ShouldBe(new PropertyStatusDto(property.Id, "p-Mixed", status, version));

        var query = new[] { property }.AsQueryable();
        query
            .ProjectTo<PropertyDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(_mapper.Map<PropertyDto>(property));
        query
            .ProjectTo<PropertySummaryDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(_mapper.Map<PropertySummaryDto>(property));
        query
            .ProjectTo<PropertyStatusDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(_mapper.Map<PropertyStatusDto>(property));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BuildingResponseShouldPreserveItsPropertyAndStoredVersion(bool inactive)
    {
        var propertyId = Guid.NewGuid();
        var building = Building.Create(propertyId, " b-Mixed ", " Building ");
        if (inactive)
        {
            building.Deactivate();
        }
        const uint version = 1234567;
        SetStoredValue(building, nameof(Building.Version), version);

        _mapper
            .Map<BuildingDto>(building)
            .ShouldBe(
                new BuildingDto(
                    building.Id,
                    propertyId,
                    "b-Mixed",
                    "Building",
                    inactive ? "inactive" : "active",
                    version
                )
            );

        new[] { building }
            .AsQueryable()
            .ProjectTo<BuildingDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(_mapper.Map<BuildingDto>(building));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void FloorResponseShouldPreserveAncestorsAndNullableDisplayOrder(
        bool inactive,
        bool clearDisplayOrder
    )
    {
        var propertyId = Guid.NewGuid();
        var buildingId = Guid.NewGuid();
        var floor = Floor.Create(propertyId, buildingId, " f-Mixed ", " Original ", 12);
        int? displayOrder = clearDisplayOrder ? null : 12;
        floor.UpdateDetails(" Floor ", displayOrder);
        if (inactive)
        {
            floor.Deactivate();
        }
        const uint version = 7654321;
        SetStoredValue(floor, nameof(Floor.Version), version);

        _mapper
            .Map<FloorDto>(floor)
            .ShouldBe(
                new FloorDto(
                    floor.Id,
                    propertyId,
                    buildingId,
                    "f-Mixed",
                    "Floor",
                    displayOrder,
                    inactive ? "inactive" : "active",
                    version
                )
            );

        new[] { floor }
            .AsQueryable()
            .ProjectTo<FloorDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(_mapper.Map<FloorDto>(floor));
    }

    [TestCase(typeof(PropertyDto))]
    [TestCase(typeof(PropertySummaryDto))]
    [TestCase(typeof(PropertyStatusDto))]
    [TestCase(typeof(BuildingDto))]
    [TestCase(typeof(FloorDto))]
    public void UnknownStatusShouldFailInsteadOfProducingAnUndocumentedString(Type destinationType)
    {
        object entity =
            destinationType == typeof(BuildingDto)
                ? Building.Create(Guid.NewGuid(), "B", "Building")
            : destinationType == typeof(FloorDto)
                ? Floor.Create(Guid.NewGuid(), Guid.NewGuid(), "F", "Floor", null)
            : Property.Create("P", "Property");
        SetStoredValue(entity, nameof(Property.Status), (PropertyStatus)99);

        var exception = Should.Throw<AutoMapperMappingException>(() =>
            _mapper.Map(entity, entity.GetType(), destinationType)
        );

        exception.GetBaseException().ShouldBeOfType<ArgumentOutOfRangeException>();
    }

    private static void SetStoredValue(object entity, string memberName, object value)
    {
        // Reproduce database materialization without adding setters to the Domain or using a database in unit tests.
        entity.GetType().GetProperty(memberName)!.SetValue(entity, value);
    }
}
