internal static class AspireExtensions
{
    public static IResourceBuilder<T> WithAspNetCoreEnvironment<T>(this IResourceBuilder<T> builder)
        where T : IResourceWithEnvironment
    {
        builder.WithEnvironment(context =>
        {
            var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            var isPublished = context.ExecutionContext.IsPublishMode;
            context.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] =
                environment ?? (isPublished ? "Production" : "Development");

            if (isPublished)
            {
                // The Azure ingress is the only way in, so its forwarded client IP can be trusted.
                context.EnvironmentVariables["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "true";
            }
        });

        return builder;
    }
}
