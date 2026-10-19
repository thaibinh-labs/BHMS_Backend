using System.Net;
using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Endpoints;
using BHMS_Backend.Web.Mapping;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class MappingConfigurationTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void RegistrationShouldValidateWithoutAnExplicitLicense(string? licenseKey)
    {
        var builder = CreateBuilder(licenseKey);
        using var host = builder.Build();

        host.Services.GetRequiredService<IOptions<MapperConfigurationExpression>>()
            .Value.LicenseKey.ShouldBeNull();
        Should.NotThrow(() =>
            host
                .Services.GetRequiredService<AutoMapper.IConfigurationProvider>()
                .AssertConfigurationIsValid()
        );
    }

    [Test]
    public void RegistrationShouldForwardConfiguredLicenseWithoutRequiringValidation()
    {
        const string syntheticLicense = "synthetic-license-configuration-probe";
        var builder = CreateBuilder(syntheticLicense);
        using var host = builder.Build();

        // Inspect configuration only: this is not a valid license or a license acceptance test.
        host.Services.GetRequiredService<IOptions<MapperConfigurationExpression>>()
            .Value.LicenseKey.ShouldBe(syntheticLicense);
    }

    [Test]
    public void MappersShouldShareOneConfigurationAcrossScopes()
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        using var firstScope = host.Services.CreateScope();
        using var secondScope = host.Services.CreateScope();

        var configuration = host.Services.GetRequiredService<AutoMapper.IConfigurationProvider>();
        firstScope
            .ServiceProvider.GetRequiredService<IMapper>()
            .ConfigurationProvider.ShouldBeSameAs(configuration);
        secondScope
            .ServiceProvider.GetRequiredService<IMapper>()
            .ConfigurationProvider.ShouldBeSameAs(configuration);
        host.Services.GetServices<AutoMapper.IConfigurationProvider>().Count().ShouldBe(1);
    }

    [Test]
    public void RegistrationShouldNotDiscoverProfilesFromTheTestAssembly()
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();

        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        Should.Throw<AutoMapperMappingException>(() =>
            mapper.Map<MappingProbeDestination>(new MappingProbeSource("probe"))
        );
    }

    [Test]
    public void ProductionRegistrationShouldDiscoverAllPropertyHierarchyMaps()
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();
        var property = Property.Create("p-Mixed", "Property");
        var building = Building.Create(property.Id, "b-Mixed", "Building");
        var floor = Floor.Create(property.Id, building.Id, "f-Mixed", "Floor", null);

        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        mapper.Map<PropertyDto>(property).Code.ShouldBe("p-Mixed");
        mapper.Map<PropertySummaryDto>(property).Code.ShouldBe("p-Mixed");
        mapper.Map<PropertyStatusDto>(property).Status.ShouldBe("active");
        mapper.Map<BuildingDto>(building).PropertyId.ShouldBe(property.Id);
        mapper.Map<FloorDto>(floor).BuildingId.ShouldBe(building.Id);
    }

    [Test]
    public void ProductionRegistrationShouldDiscoverInfrastructureMaps()
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();
        var user = new ApplicationUser { UserName = "login", DisplayName = null };
        var stored = (AuditEvent)Activator.CreateInstance(typeof(AuditEvent), nonPublic: true)!;

        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        mapper.Map<UserAccountSnapshot>(user).LoginIdentifier.ShouldBe("login");
        mapper.Map<AuditActorDto>(user).DisplayName.ShouldBeEmpty();
        mapper.Map<AuditSummaryDto>(stored).PropertyId.ShouldBeNull();
    }

    [Test]
    public void CapabilityProfileShouldValidateIndependently()
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddProfile<CapabilityMappingProfile>();
            },
            NullLoggerFactory.Instance
        );

        Should.NotThrow(configuration.AssertConfigurationIsValid);
    }

    [Test]
    public void CapabilityMappingShouldPreserveCatalogValuesAndEligibility()
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();

        var items = mapper.Map<CapabilityResponse[]>(CapabilityCatalog.All);

        items.ShouldBe(
            CapabilityCatalog
                .All.Select(value => new CapabilityResponse(
                    value.Key,
                    value.Module,
                    value.Action,
                    CapabilityCatalog.IsPropertyEligible(value.Key)
                ))
                .ToArray()
        );
    }

    [TestCase("unknown.capability")]
    [TestCase("")]
    public void UnknownCapabilityMetadataShouldNotBecomePropertyEligible(string key)
    {
        var builder = CreateBuilder();
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();

        mapper
            .Map<CapabilityResponse>(
                new CapabilityDefinition(key, "module", "action", CapabilityRisk.Standard)
            )
            .ShouldBe(new CapabilityResponse(key, "module", "action", false));
    }

    [Test]
    public void RegisteredProfileShouldMapRecordsUsingPublicConstructors()
    {
        var builder = CreateBuilder();
        builder.Services.Configure<MapperConfigurationExpression>(configuration =>
            configuration.AddProfile<MappingProbeProfile>()
        );
        using var host = builder.Build();
        var mapper = host.Services.GetRequiredService<IMapper>();

        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        mapper
            .Map<MappingProbeDestination>(new MappingProbeSource("probe"))
            .ShouldBe(new MappingProbeDestination("probe"));
    }

    [Test]
    public void ValidationShouldRejectMappingsThatRequirePrivateConstructors()
    {
        var builder = CreateBuilder();
        builder.Services.Configure<MapperConfigurationExpression>(configuration =>
            configuration.CreateMap<MappingProbeSource, PrivateConstructorDestination>()
        );
        using var host = builder.Build();

        Should.Throw<AutoMapperConfigurationException>(() =>
            host
                .Services.GetRequiredService<AutoMapper.IConfigurationProvider>()
                .AssertConfigurationIsValid()
        );
    }

    [Test]
    public async Task WebShouldStartWithoutAnExplicitLicense()
    {
        await using var rootFactory = new ProblemDetailsWebApiFactory();
        await using var factory = rootFactory.WithWebHostBuilder(builder =>
            builder.UseSetting("AutoMapper:LicenseKey", string.Empty)
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost"),
            }
        );

        var response = await client.GetAsync("/");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location?.OriginalString.ShouldBe("/scalar");
        factory
            .Services.GetRequiredService<AutoMapper.IConfigurationProvider>()
            .AssertConfigurationIsValid();
    }

    [Test]
    public async Task WebShouldRejectInvalidMappingBeforeDatabaseInitialization()
    {
        await using var rootFactory = new ProblemDetailsWebApiFactory();
        await using var factory = rootFactory.WithWebHostBuilder(builder =>
            builder
                .UseEnvironment("Development")
                .ConfigureTestServices(services =>
                    services.Configure<MapperConfigurationExpression>(configuration =>
                        configuration.AddProfile<InvalidMappingProbeProfile>()
                    )
                )
        );

        Should.Throw<AutoMapperConfigurationException>(() =>
        {
            using var client = factory.CreateClient();
        });
    }

    private static HostApplicationBuilder CreateBuilder(string? licenseKey = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["AutoMapper:LicenseKey"] = licenseKey;
        builder.AddMappingServices();
        return builder;
    }

    public sealed record MappingProbeSource(string Value);

    public sealed record MappingProbeDestination(string Value);

    public sealed record InvalidMappingProbeDestination(string MissingValue);

    public sealed class MappingProbeProfile : Profile
    {
        public MappingProbeProfile()
        {
            CreateMap<MappingProbeSource, MappingProbeDestination>();
        }
    }

    public sealed class InvalidMappingProbeProfile : Profile
    {
        public InvalidMappingProbeProfile()
        {
            CreateMap<MappingProbeSource, InvalidMappingProbeDestination>();
        }
    }

    public sealed class PrivateConstructorDestination
    {
        private PrivateConstructorDestination(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }
}
