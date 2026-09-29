using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.AddServiceDefaults();

builder.AddKeyVaultIfConfigured();
builder.AddApplicationServices();
builder.AddInfrastructureServices();
builder.AddWebServices();

var app = builder.Build();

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

if (app.Environment.IsDevelopment()
    || app.Configuration.GetValue<bool>($"{BootstrapOwnerOptions.SectionName}:Enabled"))
{
    await app.SeedDatabaseAsync();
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
        .AddPreferredSecuritySchemes("Bearer")
        .EnablePersistentAuthentication();
});

app.Map("/", () => Results.Redirect("/scalar"));

app.MapDefaultEndpoints();
app.MapEndpoints(typeof(Program).Assembly);


app.Run();
