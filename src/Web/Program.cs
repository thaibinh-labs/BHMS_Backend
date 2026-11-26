using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddKeyVaultIfConfigured();
builder.AddMappingServices();
builder.Services.AddApplicationServices(builder.Configuration);
builder.AddInfrastructureServices();
builder.AddWebServices();

var app = builder.Build();

// Fail before database initialization or serving requests when a mapping is invalid.
app.Services.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();

app.UseRequestLocalization();
app.Use(
    async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            // Exception handling can clear the headers set by request localization.
            var headers = context.Response.Headers;
            headers.ContentLanguage = context
                .Features.Get<IRequestCultureFeature>()!
                .RequestCulture.UICulture.Name;
            if (context.Response.StatusCode is >= 400 and <= 599)
            {
                var vary = headers.GetCommaSeparatedValues(HeaderNames.Vary);
                if (
                    !vary.Contains("*", StringComparer.Ordinal)
                    && !vary.Contains(HeaderNames.AcceptLanguage, StringComparer.OrdinalIgnoreCase)
                )
                {
                    headers.AppendCommaSeparatedValues(
                        HeaderNames.Vary,
                        HeaderNames.AcceptLanguage
                    );
                }

                var cache = headers.GetCommaSeparatedValues(HeaderNames.CacheControl);
                if (!cache.Contains("no-store", StringComparer.OrdinalIgnoreCase))
                {
                    headers.AppendCommaSeparatedValues(HeaderNames.CacheControl, "no-store");
                }
            }

            return Task.CompletedTask;
        });
        await next(context);
    }
);
app.UseExceptionHandler();
app.UseStatusCodePages(context =>
    ApiProblemDetailsDefaults.WriteAsync(
        context.HttpContext,
        new ProblemDetails { Status = context.HttpContext.Response.StatusCode },
        context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
    )
);

if (app.Environment.IsDevelopment())
{
    await app.MigrateDatabaseAsync();
}
else
{
    app.UseHsts();
}

if (
    app.Environment.IsDevelopment()
    || app.Configuration.GetValue<bool>($"{BootstrapOwnerOptions.SectionName}:Enabled")
)
{
    await app.SeedDatabaseAsync();
}

// Explicit maintenance command; never runs during normal startup or outside Development.
var resetArgument = args.SingleOrDefault(argument =>
    argument.StartsWith("--reset-development-access=", StringComparison.Ordinal)
);
if (resetArgument is not null)
{
    if (
        !app.Environment.IsDevelopment()
        || !Guid.TryParse(resetArgument.Split('=', 2)[1], out var ownerId)
    )
    {
        throw new InvalidOperationException(
            "Access reset requires Development and a valid protected Owner ID."
        );
    }
    await using var resetScope = app.Services.CreateAsyncScope();
    var reset = await resetScope
        .ServiceProvider.GetRequiredService<IAccessService>()
        .ResetDevelopmentAccessAsync(ownerId);
    if (reset.IsFailure)
    {
        throw new InvalidOperationException("Access reset was rejected.");
    }

    return;
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseCors(BrowserCorsPolicy.Name);
app.UseAuthentication();

// After authentication so a policy can count per user; before the active-account check so a
// rejected request costs no database lookup.
app.UseRateLimiter();
app.UseMiddleware<ActiveAccountMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    // Tooling and probes never see a 429.
    app.MapOpenApi().AllowAnonymous().DisableRateLimiting();
    app.MapScalarApiReference(options =>
        {
            options
                .AddPreferredSecuritySchemes(OpenApiSecurityNames.Bearer)
                .EnablePersistentAuthentication();
        })
        .AllowAnonymous()
        .DisableRateLimiting();

    app.Map("/", () => Results.Redirect("/scalar")).AllowAnonymous().DisableRateLimiting();
}

app.MapDefaultEndpoints();
app.MapEndpoints(typeof(Program).Assembly);

app.Run();
