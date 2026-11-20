using BHMS_Backend.Shared;

namespace BHMS_Backend.TestAppHost;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = DistributedApplication.CreateBuilder(args);

        builder
            .AddPostgres(Services.DatabaseServer)
            .WithImageTag(Services.PostgresImageTag)
            .AddDatabase(Services.Database, Services.DatabaseName);

        builder.AddAzureStorage(Services.Storage).RunAsEmulator().AddBlobs(Services.Blobs);

        builder.Build().Run();
    }
}
