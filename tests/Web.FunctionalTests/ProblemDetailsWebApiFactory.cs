using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

internal sealed class ProblemDetailsWebApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder
            .UseEnvironment("Production")
            .UseSetting(
                BHMS_Backend.Shared.Services.DatabaseConnectionString,
                "Host=localhost;Database=unused;Username=unused;Password=unused");

        builder.ConfigureTestServices(services =>
            services.AddTransient<IStartupFilter, ProblemDetailsContractStartupFilter>());
    }
}
