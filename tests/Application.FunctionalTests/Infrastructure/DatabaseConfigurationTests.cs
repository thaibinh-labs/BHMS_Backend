using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class DatabaseConfigurationTests : TestBase
{
    [Test]
    public void WebShouldResolveDatabaseInjectedByTestAppHost()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var connectionString = context.Database.GetConnectionString();

        connectionString.ShouldNotBeNullOrWhiteSpace();
        context.Database.GetDbConnection().Database.ShouldBe(Services.DatabaseName);
    }
}
