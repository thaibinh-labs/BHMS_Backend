using Amazon.S3;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Data.Interceptors;
using BHMS_Backend.Infrastructure.Idempotency;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Infrastructure.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static void AddInfrastructureServices(this IHostApplicationBuilder builder)
    {
        var connectionString = builder.Configuration.GetConnectionString(Services.Database);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Required configuration '{Services.DatabaseConnectionString}' is missing. "
                    + "Supply it through Aspire, user-secrets, an environment variable, or the deployment secret store."
            );
        }

        builder.Services.AddScoped<ISaveChangesInterceptor, AuditableEntityInterceptor>();
        builder.Services.AddScoped<ISaveChangesInterceptor, DispatchDomainEventsInterceptor>();

        builder.Services.AddDbContext<ApplicationDbContext>(
            (sp, options) =>
            {
                options.AddInterceptors(sp.GetServices<ISaveChangesInterceptor>());
                options.UseNpgsql(connectionString);
            }
        );

        builder.Services.AddDbContextFactory<AuditDbContext>(options =>
            options.UseNpgsql(connectionString)
        );

        // Aspire enables an EF Core retry strategy for transient database failures by default.
        // Because this application manages explicit transactions with BeginTransactionAsync(),
        // disable automatic retries so transaction boundaries remain under application control.
        // If retries are required, the entire transaction must instead be executed through
        // DbContext.Database.CreateExecutionStrategy().
        builder.EnrichNpgsqlDbContext<ApplicationDbContext>(settings =>
            settings.DisableRetry = true
        );

        builder
            .Services.AddHealthChecks()
            .AddCheck<PostgreSqlReadinessHealthCheck>(
                "postgresql",
                failureStatus: HealthStatus.Unhealthy,
                tags: [HealthCheckTags.Ready],
                timeout: TimeSpan.FromSeconds(3)
            );

        builder.Services.AddScoped<IApplicationDbContext>(provider =>
            provider.GetRequiredService<ApplicationDbContext>()
        );
        builder.Services.AddScoped<IPropertySequences, PropertySequences>();
        builder.Services.AddSingleton<
            IDatabaseExceptionClassifier,
            PostgreSqlDatabaseExceptionClassifier
        >();

        builder.Services.AddScoped<ApplicationDbContextInitialiser>();

        builder.AddFileStorage();

        builder
            .Services.AddOptions<IdempotencyOptions>()
            .Bind(builder.Configuration.GetSection(IdempotencyOptions.SectionName))
            .Validate(
                IdempotencyOptions.AreValid,
                $"'{IdempotencyOptions.SectionName}' needs a DigestKeyId and a base64 DigestKey "
                    + "of at least 32 bytes supplied by a secret provider."
            )
            .ValidateOnStart();
        builder.Services.AddScoped<IdempotencyStore>();
        builder.Services.AddScoped<IMutationCommitHook>(provider =>
            provider.GetRequiredService<IdempotencyStore>()
        );

        builder
            .Services.AddOptions<BootstrapOwnerOptions>()
            .Bind(builder.Configuration.GetSection(BootstrapOwnerOptions.SectionName))
            .Validate(
                BootstrapOwnerOptions.AreValid,
                $"'{BootstrapOwnerOptions.SectionName}' must be disabled without credentials, "
                    + "or enabled with a valid email and password supplied by a secret provider."
            )
            .ValidateOnStart();

        builder.Services.AddAuthentication().AddBearerToken(IdentityConstants.BearerScheme);

        builder.Services.AddAuthorizationBuilder();

        builder
            .Services.AddIdentityCore<ApplicationUser>()
            .AddErrorDescriber<LocalizedIdentityErrorDescriber>()
            .AddRoles<ApplicationRole>()
            .AddRoleValidator<ProtectedRoleValidator>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddApiEndpoints();

        builder.Services.Configure<IdentityOptions>(options =>
        {
            options.SignIn.RequireConfirmedAccount = true;
            // The specification sets no password policy; Owner accounts hold full authority, so
            // the policy is stated here instead of relying on framework defaults.
            options.Password.RequiredLength = 8;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        });
        builder.Services.AddSingleton<
            IUserConfirmation<ApplicationUser>,
            ActiveAccountConfirmation
        >();

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IIdentityService, IdentityService>();
        builder.Services.AddScoped<IUserAccountStore, UserAccountStore>();
        builder.Services.AddScoped<AccessReader>();
        builder.Services.AddScoped<IAccessReader>(services =>
            services.GetRequiredService<AccessReader>()
        );
        builder.Services.AddScoped<IAccessStore, AccessStore>();
        builder.Services.AddScoped<IPropertyScopeResolver, PropertyScopeResolver>();
        builder.Services.AddScoped<IAuditEventWriter, AuditEventWriter>();
        builder
            .Services.AddDataProtection()
            .SetApplicationName("BHMS")
            .PersistKeysToDbContext<ApplicationDbContext>();
        builder.Services.AddSingleton<IAuditCursorCodec, AuditCursorCodec>();
        builder.Services.AddScoped<IAuditReadStore, AuditReadStore>();
    }

    private static void AddFileStorage(this IHostApplicationBuilder builder)
    {
        // Neither store has a health check: a storage outage must not take the whole API out of
        // rotation.
        var s3 = builder.Configuration.GetSection(S3FileStoreOptions.SectionName);

        if (!s3.Exists())
        {
            builder.AddAzureBlobServiceClient(
                Services.Blobs,
                settings => settings.DisableHealthChecks = true
            );
            builder.Services.AddSingleton<IFileStore, BlobFileStore>();

            return;
        }

        builder
            .Services.AddOptions<S3FileStoreOptions>()
            .Bind(s3)
            .Validate(
                S3FileStoreOptions.AreValid,
                $"'{S3FileStoreOptions.SectionName}' needs an HTTPS ServiceUrl, a Region, an "
                    + "AccessKeyId and a SecretAccessKey supplied by a secret provider."
            )
            .ValidateOnStart();
        builder.Services.AddSingleton<IAmazonS3>(provider =>
            S3FileStore.CreateClient(
                provider.GetRequiredService<IOptions<S3FileStoreOptions>>().Value
            )
        );
        builder.Services.AddSingleton<IFileStore, S3FileStore>();
    }
}
