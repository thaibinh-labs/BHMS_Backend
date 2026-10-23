using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.AddServiceDefaults();

builder.AddKeyVaultIfConfigured();
builder.AddMappingServices();
builder.AddApplicationServices();
builder.AddInfrastructureServices();
builder.AddWebServices();

var app = builder.Build();

// Fail before database initialization or serving requests when a mapping is invalid.
app.Services.GetRequiredService<AutoMapper.IConfigurationProvider>().AssertConfigurationIsValid();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseStatusCodePages();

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
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<ActiveAccountMiddleware>();
app.UseAuthorization();

app.MapOpenApi();
app.MapScalarApiReference(options =>
{
    options
        .AddPreferredSecuritySchemes(OpenApiSecurityNames.Bearer)
        .EnablePersistentAuthentication();
});

app.Map("/", () => Results.Redirect("/scalar"));

app.MapDefaultEndpoints();
app.MapEndpoints(typeof(Program).Assembly);

app.Run();
