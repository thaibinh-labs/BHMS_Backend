using BHMS_Backend.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Configuration;

public class DatabaseConfigurationTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void AddInfrastructureServicesShouldFailFastWhenConnectionStringIsMissing(
        string? connectionString
    )
    {
        var builder = CreateBuilder(connectionString);

        var exception = Should.Throw<InvalidOperationException>(() =>
            builder.AddInfrastructureServices()
        );

        exception.Message.ShouldBe(
            $"Required configuration '{Services.DatabaseConnectionString}' is missing. "
                + "Supply it through Aspire, user-secrets, an environment variable, or the deployment secret store."
        );
        exception.Message.ShouldNotContain("Password=");
    }

    [Test]
    public void AddInfrastructureServicesShouldAcceptCanonicalConnectionStringKey()
    {
        var builder = CreateBuilder("Host=localhost;Database=bhms_test;Username=test_user");

        Should.NotThrow(() => builder.AddInfrastructureServices());
    }

    private static HostApplicationBuilder CreateBuilder(string? connectionString)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        if (connectionString is not null)
        {
            builder.Configuration[Services.DatabaseConnectionString] = connectionString;
        }

        return builder;
    }
}
