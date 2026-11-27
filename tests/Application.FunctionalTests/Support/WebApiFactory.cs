using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
// The factory's Services property hides the shared service names.
using SharedServices = BHMS_Backend.Shared.Services;

namespace BHMS_Backend.Application.FunctionalTests.Support;

public class WebApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder
            .UseSetting(SharedServices.DatabaseConnectionString, connectionString)
            .UseSetting(
                SharedServices.BlobsConnectionString,
                FunctionalTestSetup.BlobsConnectionString
            )
            // Local bootstrap secrets must not seed personal users into test fixtures.
            // Bootstrap tests supply their own explicit options.
            .UseSetting("Idempotency:DigestKeyId", "test-1")
            .UseSetting("Idempotency:DigestKey", "2hE8qD5Vsm6bnAxuUaZXkXf6FGRaFMIm2frIRzDLZ44=")
            .UseSetting("RateLimiting:Global:User:TokenLimit", "100000")
            .UseSetting("RateLimiting:Global:User:TokensPerSecond", "100000")
            .UseSetting("RateLimiting:Global:Anonymous:TokenLimit", "100000")
            .UseSetting("RateLimiting:Global:Anonymous:TokensPerSecond", "100000")
            .UseSetting("Identity:BootstrapOwner:Enabled", "false")
            .UseSetting("Identity:BootstrapOwner:Email", "")
            .UseSetting("Identity:BootstrapOwner:Password", "");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUser>().AddScoped<IUser, TestCurrentUser>();
            services.AddScoped<ApplicationAuditService>();
            services.RemoveAll<IAuditService>().AddScoped<IAuditService, TestAuditService>();
            services.AddScoped<AuditEventWriter>();
            services
                .RemoveAll<IAuditEventWriter>()
                .AddScoped<IAuditEventWriter, TestAuditEventWriter>();
            services
                .RemoveAll<IApplicationDbContext>()
                .AddScoped<IApplicationDbContext>(provider =>
                    TestDbContext.Resolve(provider.GetRequiredService<ApplicationDbContext>())
                );
        });
    }
}
