using BHMS_Backend.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    private const string ApplicationObservabilitySource = "BHMS_Backend.Application";
    private const string IdentityMeterName = "Microsoft.AspNetCore.Identity";
    private const string RateLimitingMeterName = "Microsoft.AspNetCore.RateLimiting";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder
            .Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(ApplicationObservabilitySource)
                    // Sign-in attempts by result (failure, locked out): the guessing signal, with
                    // no identifier in the data.
                    .AddMeter(IdentityMeterName)
                    // Rate limit leases and rejections.
                    .AddMeter(RateLimitingMeterName);
            })
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(builder.Environment.ApplicationName)
                    .AddSource(ApplicationObservabilitySource)
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = false;
                    })
                    .AddHttpClientInstrumentation(options =>
                    {
                        options.RecordException = false;
                    });
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var useOtlpExporter = !string.IsNullOrWhiteSpace(
            builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
        );

        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder
            .Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), [HealthCheckTags.Live]);

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        static HealthCheckOptions ForTag(string tag) =>
            new()
            {
                AllowCachingResponses = false,
                Predicate = registration => registration.Tags.Contains(tag),
                ResponseWriter = static async (context, report) =>
                {
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    await context.Response.WriteAsync(report.Status.ToString());
                },
            };

        app.MapHealthChecks("/health/live", ForTag(HealthCheckTags.Live))
            .AllowAnonymous()
            .DisableRateLimiting();
        app.MapHealthChecks("/health/ready", ForTag(HealthCheckTags.Ready))
            .AllowAnonymous()
            .DisableRateLimiting();

        // Keep the original Aspire readiness path as a compatibility alias.
        app.MapHealthChecks("/health", ForTag(HealthCheckTags.Ready))
            .AllowAnonymous()
            .DisableRateLimiting();

        return app;
    }
}
