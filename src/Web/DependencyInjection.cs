using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Azure.Identity;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Infrastructure.Localization;
using BHMS_Backend.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static void AddMappingServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddAutoMapper(
            configuration =>
            {
                configuration.ShouldUseConstructor = constructor => constructor.IsPublic;

                var licenseKey = builder.Configuration["AutoMapper:LicenseKey"];
                if (!string.IsNullOrWhiteSpace(licenseKey))
                {
                    configuration.LicenseKey = licenseKey;
                }
            },
            typeof(IApplicationDbContext),
            typeof(ApplicationDbContext),
            typeof(Program)
        );
    }

    public static void AddWebServices(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(
                CultureInfo.InvariantCulture,
                CultureInfo.GetCultureInfo("en")
            );
            options.SupportedCultures = [CultureInfo.InvariantCulture];
            options.SupportedUICultures =
            [
                CultureInfo.GetCultureInfo("en"),
                CultureInfo.GetCultureInfo("vi"),
            ];
            options.FallBackToParentCultures = false;
            options.FallBackToParentUICultures = true;
            options.ApplyCurrentCultureToResponseHeaders = true;
            options.RequestCultureProviders = [new AcceptLanguageUiCultureProvider()];
        });

        builder.Services.AddScoped<IUser, CurrentUser>();

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<ActiveAccountMiddleware>();

        builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
        builder.Services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = ApiProblemDetailsDefaults.Customize
        );
        builder.Services.AddSingleton<
            IAuthorizationMiddlewareResultHandler,
            ProblemDetailsAuthorizationMiddlewareResultHandler
        >();

        // No BHMS request body comes close to 1 MB; Kestrel answers 413 before reading more.
        builder.Services.Configure<KestrelServerOptions>(options =>
            options.Limits.MaxRequestBodySize = 1024 * 1024
        );

        builder.Services.AddEndpointsApiExplorer();

        builder.Services.AddOpenApi(options =>
        {
            options.AddOperationTransformer<ApiExceptionOperationTransformer>();
            options.AddOperationTransformer<BearerSecurityOperationTransformer>();
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
        });

        builder.Services.AddSingleton<TenantRateLimitPolicy>();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            // A misspelled member must fail, not be dropped: an omitted optional member can mean
            // "clear this value". A type opts out with [JsonUnmappedMemberHandling(Skip)].
            options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            options.SerializerOptions.TypeInfoResolver =
                options.SerializerOptions.TypeInfoResolver!.WithAddedModifier(
                    SensitiveFieldJsonModifier.Apply
                );
        });

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(
                IdentityRateLimitPolicy.Name,
                IdentityRateLimitPolicy.CreatePartition
            );
            options.AddPolicy(
                IdentityRateLimitPolicy.RefreshName,
                IdentityRateLimitPolicy.CreateRefreshPartition
            );
            options.OnRejected = IdentityRateLimitPolicy.WriteRetryAfterAsync;
        });

        builder
            .Services.AddOptions<BrowserCorsOptions>()
            .Bind(builder.Configuration.GetSection(BrowserCorsOptions.SectionName))
            .Validate(
                BrowserCorsOptions.AreValid,
                $"'{BrowserCorsOptions.SectionName}:AllowedOrigins' must contain at least one "
                    + "absolute HTTP(S) origin without paths, wildcards, query strings, fragments, or trailing slashes."
            )
            .ValidateOnStart();

        builder.Services.AddCors();
        builder.Services.AddSingleton<IConfigureOptions<CorsOptions>, ConfigureBrowserCorsPolicy>();
    }

    public static void AddKeyVaultIfConfigured(this IHostApplicationBuilder builder)
    {
        var keyVaultUri = builder.Configuration["AZURE_KEY_VAULT_ENDPOINT"];
        if (!string.IsNullOrWhiteSpace(keyVaultUri))
        {
            builder.Configuration.AddAzureKeyVault(
                new Uri(keyVaultUri),
                new DefaultAzureCredential()
            );
        }
    }
}
