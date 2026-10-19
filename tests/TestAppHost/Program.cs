using BHMS_Backend.Shared;

namespace BHMS_Backend.TestAppHost;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = DistributedApplication.CreateBuilder(args);

        builder
            .AddPostgres(Services.DatabaseServer)
            .AddDatabase(Services.Database, Services.DatabaseName);

        builder.Build().Run();
    }
}
