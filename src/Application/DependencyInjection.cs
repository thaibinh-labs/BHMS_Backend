using System.Reflection;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Application.Users.Auditing;
using Microsoft.Extensions.Hosting;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static void AddApplicationServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<MutationExecutor>();
        builder.Services.AddScoped<UserAccountMutationRunner>();
        builder.Services.AddScoped<AuditReadAccess>();
        builder.Services.AddScoped<AuditSearchNormalizer>();
        builder.Services.AddScoped<AuditIdentityEnricher>();
        builder.Services.AddScoped<AccessAuditReferenceEnricher>();
        // Construct now so invalid or duplicate definitions fail before serving requests.
        builder.Services.AddSingleton(
            new AuditContractCatalog(
                [
                    new PropertyAuditDefinitions(),
                    new BuildingAuditDefinitions(),
                    new FloorAuditDefinitions(),
                    new RoomAuditDefinitions(),
                    new UserAuditDefinitions(),
                    new AccessAuditDefinitions(),
                ],
                AccessAuditDefinitions.RoleRead
            )
        );
        builder.Services.AddSingleton<AuditReadProjector>();
        builder.Services.AddScoped<ApplicationAuditService>();
        builder.Services.AddScoped<IAuditService>(services =>
            services.GetRequiredService<ApplicationAuditService>()
        );
        builder.Services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        builder
            .Services.AddOptions<UseCaseObservabilityOptions>()
            .Bind(builder.Configuration.GetSection(UseCaseObservabilityOptions.SectionName))
            .Validate(
                options => options.SlowRequestThresholdMilliseconds is > 0 and <= 600_000,
                "Observability:UseCases:SlowRequestThresholdMilliseconds must be between 1 and 600000."
            )
            .ValidateOnStart();

        builder.Services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(AuthorizationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
        });
    }
}
