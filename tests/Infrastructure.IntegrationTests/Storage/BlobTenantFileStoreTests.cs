using System.Text;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using BHMS_Backend.Infrastructure.Storage;
using BHMS_Backend.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Storage;

/// <summary>The file store against a real Azurite, started by the test app host.</summary>
public sealed class BlobTenantFileStoreTests
{
    private DistributedApplication? _app;
    private BlobServiceClient _service = null!;
    private BlobTenantFileStore _store = null!;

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
        _store = new BlobTenantFileStore(_service, NullLogger<BlobTenantFileStore>.Instance);
    }

    [OneTimeTearDown]
    public async Task StopAzurite()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private static async Task<string> ReadAsync(Stream? stream)
    {
        stream.ShouldNotBeNull();
        await using (stream)
        {
            using var reader = new StreamReader(stream);

            return await reader.ReadToEndAsync();
        }
    }

    [Test]
    public async Task ASavedFileShouldBeReadBackAndReplacedUnderTheSameKey()
    {
        var key = $"t/{Guid.NewGuid():N}";
        await _store.SaveAsync(key, Bytes("first"), "image/png");

        (await ReadAsync(await _store.OpenReadAsync(key))).ShouldBe("first");

        await _store.SaveAsync(key, Bytes("second"), "application/pdf");
        (await ReadAsync(await _store.OpenReadAsync(key))).ShouldBe("second");
    }

    [Test]
    public async Task AMissingKeyShouldReadAsNullAndDeleteWithoutError()
    {
        var key = $"t/{Guid.NewGuid():N}";

        (await _store.OpenReadAsync(key)).ShouldBeNull();
        await _store.DeleteAsync(key);

        await _store.SaveAsync(key, Bytes("x"), "image/png");
        await _store.DeleteAsync(key);
        await _store.DeleteAsync(key);
        (await _store.OpenReadAsync(key)).ShouldBeNull();
    }

    [Test]
    public async Task TheContainerShouldBePrivate()
    {
        await _store.SaveAsync($"t/{Guid.NewGuid():N}", Bytes("x"), "image/png");

        var access = await _service
            .GetBlobContainerClient(Services.TenantFilesContainer)
            .GetAccessPolicyAsync();

        access.Value.BlobPublicAccess.ShouldBe(PublicAccessType.None);
    }

    [Test]
    public async Task DeleteAfterCommitShouldRemoveEveryKeyAndIgnoreMissingOnes()
    {
        var first = $"t/{Guid.NewGuid():N}";
        var second = $"t/{Guid.NewGuid():N}";
        await _store.SaveAsync(first, Bytes("a"), "image/png");
        await _store.SaveAsync(second, Bytes("b"), "image/png");

        await _store.DeleteAfterCommitAsync([first, $"t/{Guid.NewGuid():N}", second]);

        (await _store.OpenReadAsync(first)).ShouldBeNull();
        (await _store.OpenReadAsync(second)).ShouldBeNull();
    }
}
