using BHMS_Backend.Shared;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddAzureContainerAppEnvironment("aca-env");

var databaseServer = builder
    .AddAzurePostgresFlexibleServer(Services.DatabaseServer)
    .WithPasswordAuthentication()
    .RunAsContainer(container =>
        container
            .WithImageTag(Services.PostgresImageTag)
            .WithLifetime(ContainerLifetime.Persistent)
            .WithDataVolume("bhms-postgres-data")
    )
    .AddDatabase(Services.Database, Services.DatabaseName);

// Tenant identity-document files: Azurite locally, an Azure Storage account when published.
var blobs = builder
    .AddAzureStorage(Services.Storage)
    .RunAsEmulator(emulator =>
        emulator.WithLifetime(ContainerLifetime.Persistent).WithDataVolume("bhms-azurite-data")
    )
    .AddBlobs(Services.Blobs);

var web = builder
    .AddProject<Projects.Web>(Services.WebApi)
    .WithReference(databaseServer)
    .WaitFor(databaseServer)
    .WithReference(blobs)
    .WaitFor(blobs)
    .WithExternalHttpEndpoints()
    .WithAspNetCoreEnvironment()
    .WithUrlForEndpoint(
        "http",
        url =>
        {
            url.DisplayText = "Scalar API Reference";
            url.Url = "/scalar";
        }
    );

builder.Build().Run();
