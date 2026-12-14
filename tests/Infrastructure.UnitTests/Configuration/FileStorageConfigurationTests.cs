using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Storage;
using BHMS_Backend.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Configuration;

public class FileStorageConfigurationTests
{
    [TestCase(null, typeof(BlobFileStore))]
    [TestCase("https://files.example.test", typeof(S3FileStore))]
    public void TheS3SectionShouldDecideTheFileStore(string? serviceUrl, Type expected)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration[Services.DatabaseConnectionString] = "Host=localhost;Database=test";
        if (serviceUrl is not null)
        {
            builder.Configuration[$"{S3FileStoreOptions.SectionName}:ServiceUrl"] = serviceUrl;
        }

        builder.AddInfrastructureServices();

        builder
            .Services.Single(service => service.ServiceType == typeof(IFileStore))
            .ImplementationType.ShouldBe(expected);
    }

    [TestCase("https://files.example.test", "r", "id", "secret", true)]
    [TestCase("http://localhost:9090", "r", "id", "secret", true)]
    [TestCase("http://files.example.test", "r", "id", "secret", false)]
    [TestCase("files.example.test", "r", "id", "secret", false)]
    [TestCase("https://files.example.test", "", "id", "secret", false)]
    [TestCase("https://files.example.test", "r", " ", "secret", false)]
    [TestCase("https://files.example.test", "r", "id", "", false)]
    public void S3OptionsShouldRequireEverySettingAndAnEncryptedRemoteEndpoint(
        string serviceUrl,
        string region,
        string accessKeyId,
        string secretAccessKey,
        bool expected
    )
    {
        var options = new S3FileStoreOptions
        {
            ServiceUrl = serviceUrl,
            Region = region,
            AccessKeyId = accessKeyId,
            SecretAccessKey = secretAccessKey,
        };

        S3FileStoreOptions.AreValid(options).ShouldBe(expected);
    }
}
