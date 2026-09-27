using System.Reflection;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Observability;
using Microsoft.Extensions.Hosting;

namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static void AddApplicationServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        builder.Services.AddOptions<UseCaseObservabilityOptions>()
            .Bind(builder.Configuration.GetSection(UseCaseObservabilityOptions.SectionName))
            .Validate(
                options => options.SlowRequestThresholdMilliseconds is > 0 and <= 600_000,
                "Observability:UseCases:SlowRequestThresholdMilliseconds must be between 1 and 600000.")
            .ValidateOnStart();

        builder.Services.AddMediatR(cfg => {
            cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(AuthorizationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
        });
        builder.Services.AddScoped<BHMS_Backend.Application.Properties.HierarchyCommandService>();
        builder.Services.AddScoped<BHMS_Backend.Application.Properties.RoomManagementService>();
    }
}
