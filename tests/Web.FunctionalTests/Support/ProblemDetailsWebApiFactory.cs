using BHMS_Backend.Web.FunctionalTests.Hosting;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
// The factory's Services property hides the shared service names.
using SharedServices = BHMS_Backend.Shared.Services;

namespace BHMS_Backend.Web.FunctionalTests.Support;

internal sealed class ProblemDetailsWebApiFactory : WebApplicationFactory<Program>
{
    internal const string AllowedOrigin = "https://app.bhms.test";
    internal const string ViteDevelopmentOrigin = "http://localhost:3000";

    internal CollectingLogSink LogSink { get; } = new();
    internal ObservabilityProbeState ProbeState { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder
            .UseEnvironment("Production")
            .UseSetting(
                SharedServices.DatabaseConnectionString,
                "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=health-check-secret;Timeout=1;Command Timeout=1"
            )
            // Never reached: these tests do not touch Tenant files.
            .UseSetting(SharedServices.BlobsConnectionString, "UseDevelopmentStorage=true")
            .UseSetting("Cors:AllowedOrigins:0", AllowedOrigin)
            .UseSetting("Cors:AllowedOrigins:1", ViteDevelopmentOrigin)
            .UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty)
            .UseSetting("https_port", "443")
            .UseSetting("Idempotency:DigestKeyId", "test-1")
            .UseSetting("Idempotency:DigestKey", "2hE8qD5Vsm6bnAxuUaZXkXf6FGRaFMIm2frIRzDLZ44=")
            .UseSetting("RateLimiting:Global:User:TokenLimit", "100000")
            .UseSetting("RateLimiting:Global:User:TokensPerSecond", "100000")
            .UseSetting("RateLimiting:Global:Anonymous:TokenLimit", "100000")
            .UseSetting("RateLimiting:Global:Anonymous:TokensPerSecond", "100000")
            .UseSetting("OpenApi:Enabled", "true");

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
            services.AddSingleton<LocalizationProbeState>();
            services.AddTransient<
                IRequestHandler<SensitiveObservabilityRequest, string>,
                SensitiveObservabilityRequestHandler
            >();
        });
    }
}
