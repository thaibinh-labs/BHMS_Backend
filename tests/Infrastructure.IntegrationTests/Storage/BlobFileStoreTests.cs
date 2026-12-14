using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using BHMS_Backend.Infrastructure.Storage;
using BHMS_Backend.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Storage;

/// <summary>The file store against a real Azurite, started by the test app host.</summary>
public sealed class BlobFileStoreTests : FileStoreTests
{
    private DistributedApplication? _app;
    private BlobServiceClient _service = null!;

    [OneTimeSetUp]
    public async Task StartAzurite()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.TestAppHost>(
            args: [],
            configureBuilder: (options, _) =>
            {
                options.DisableDashboard = true;
            }
        );
        builder.Configuration["ASPIRE_ALLOW_UNSECURED_TRANSPORT"] = "true";

        _app = await builder.BuildAsync(cts.Token).WaitAsync(cts.Token);
        await _app.StartAsync(cts.Token).WaitAsync(cts.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(Services.Blobs, cts.Token);

        _service = new BlobServiceClient((await _app.GetConnectionStringAsync(Services.Blobs))!);
        Store = new BlobFileStore(_service, NullLogger<BlobFileStore>.Instance);
    }

    [OneTimeTearDown]
    public async Task StopAzurite()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    [Test]
    public async Task TheContainerShouldBePrivate()
    {
        await Store.SaveAsync($"t/{Guid.NewGuid():N}", Bytes("x"), "image/png");

        var access = await _service
            .GetBlobContainerClient(Services.FilesContainer)
            .GetAccessPolicyAsync();

        access.Value.BlobPublicAccess.ShouldBe(PublicAccessType.None);
    }
}
