using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MediatR;

namespace BHMS_Backend.Web.FunctionalTests;

internal sealed class ProblemDetailsWebApiFactory : WebApplicationFactory<Program>
{
    internal CollectingLogSink LogSink { get; } = new();
    internal ObservabilityProbeState ProbeState { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder
            .UseEnvironment("Production")
            .UseSetting(
                BHMS_Backend.Shared.Services.DatabaseConnectionString,
                "Host=localhost;Database=unused;Username=unused;Password=unused");

        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(new CollectingLogProvider(LogSink));
        });

        builder.ConfigureTestServices(services =>
        {
            services.AddTransient<IStartupFilter, ProblemDetailsContractStartupFilter>();
            services.AddSingleton(LogSink);
            services.AddSingleton(ProbeState);
            services.AddTransient<
                IRequestHandler<SensitiveObservabilityRequest, string>,
                SensitiveObservabilityRequestHandler>();
        });
    }
}
