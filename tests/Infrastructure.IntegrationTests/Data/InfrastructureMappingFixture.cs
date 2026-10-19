using AutoMapper;
using BHMS_Backend.Infrastructure.Auditing.Mapping;
using Microsoft.Extensions.Logging.Abstractions;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    private static readonly IMapper s_mapper = CreateInfrastructureMapper();

    [OneTimeSetUp]
    public void ValidateInfrastructureMappings()
    {
        s_mapper.ConfigurationProvider.AssertConfigurationIsValid();
    }

    private static IMapper CreateInfrastructureMapper()
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddMaps(typeof(AuditReadMappingProfile).Assembly);
            },
            NullLoggerFactory.Instance
        );
        return configuration.CreateMapper();
    }
}
