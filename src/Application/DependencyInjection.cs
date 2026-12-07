using System.Reflection;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Billing.Meters.Auditing;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Application.Invoices.Auditing;
using BHMS_Backend.Application.Payments.Auditing;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Application.Users.Auditing;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddScoped<CurrentAccess>();
        services.AddScoped<PendingFileDeletes>();
        services.AddScoped<ICurrentAccess>(services =>
            services.GetRequiredService<CurrentAccess>()
        );
        services.AddScoped<AccessAssignments>();
        services.AddScoped<AccessOnboarding>();
        services.AddScoped<AuditReadAccess>();
        services.AddScoped<AuditSearchNormalizer>();
        services.AddScoped<AuditIdentityEnricher>();
        services.AddScoped<AccessAuditReferenceEnricher>();
        // Construct now so invalid definitions or audited commands fail before serving requests.
        services.AddSingleton(CreateAuditCatalog());
        services.AddSingleton<AuditReadProjector>();
        services.AddScoped<AuditScope>();
        services.AddScoped<IAuditScope>(services => services.GetRequiredService<AuditScope>());
        services.AddScoped<AuditRecorder>();
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        services
            .AddOptions<UseCaseObservabilityOptions>()
            .Bind(configuration.GetSection(UseCaseObservabilityOptions.SectionName))
            .Validate(
                options => options.SlowRequestThresholdMilliseconds is > 0 and <= 600_000,
                "Observability:UseCases:SlowRequestThresholdMilliseconds must be between 1 and 600000."
            )
            .ValidateOnStart();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(AuthorizationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(TransactionBehaviour<,>));
        });
        return services;
    }

    internal static AuditCatalog CreateAuditCatalog() =>
        new AuditCatalog(
            [
                new PropertyAuditDefinitions(),
                new BuildingAuditDefinitions(),
                new FloorAuditDefinitions(),
                new RoomAuditDefinitions(),
                new TenantAuditDefinitions(),
                new ContractAuditDefinitions(),
                new MeterAuditDefinitions(),
                new BillingPeriodAuditDefinitions(),
                new ServiceAuditDefinitions(),
                new InvoiceAuditDefinitions(),
                new PaymentAuditDefinitions(),
                new UserAuditDefinitions(),
                new AccessAuditDefinitions(),
            ],
            AccessAuditDefinitions.ActorRead,
            Assembly.GetExecutingAssembly().GetTypes()
        );
}
