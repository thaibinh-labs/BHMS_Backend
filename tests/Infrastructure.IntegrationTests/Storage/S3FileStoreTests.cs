using Amazon.S3;
using Amazon.S3.Model;
using BHMS_Backend.Infrastructure.Storage;
using BHMS_Backend.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Storage;

/// <summary>The file store against S3Mock, a local S3-compatible service.</summary>
public sealed class S3FileStoreTests : FileStoreTests
{
    private const string Resource = "s3";
    private const string ImageTag = "5.2.3";

    private DistributedApplication? _app;
    private AmazonS3Client? _client;

    [OneTimeSetUp]
    public async Task StartS3Mock()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.TestAppHost>(
            args: [],
            configureBuilder: (options, _) =>
            {
                options.DisableDashboard = true;
            }
        );
        builder.Configuration["ASPIRE_ALLOW_UNSECURED_TRANSPORT"] = "true";
        builder
            .AddContainer(Resource, "adobe/s3mock", ImageTag)
            .WithHttpEndpoint(targetPort: 9090)
            .WithEnvironment(
                "COM_ADOBE_TESTING_S3MOCK_STORE_INITIAL_BUCKETS",
                Services.FilesContainer
            )
            .WithHttpHealthCheck("/favicon.ico");

        _app = await builder.BuildAsync(cts.Token).WaitAsync(cts.Token);
        await _app.StartAsync(cts.Token).WaitAsync(cts.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(Resource, cts.Token);

        _client = S3FileStore.CreateClient(
            new S3FileStoreOptions
            {
                ServiceUrl = _app.GetEndpoint(Resource, "http").ToString(),
                Region = "us-east-1",
                AccessKeyId = "test",
                SecretAccessKey = "test",
            }
        );
        Store = new S3FileStore(_client, NullLogger<S3FileStore>.Instance);
    }

    [OneTimeTearDown]
    public async Task StopS3Mock()
    {
        _client?.Dispose();

        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    [Test]
    public async Task SavingShouldLeaveTheCallersStreamOpen()
    {
        using var content = Bytes("x");

        await Store.SaveAsync($"t/{Guid.NewGuid():N}", content, "image/png");

        content.CanRead.ShouldBeTrue();
    }

    [Test]
    public async Task AMissingBucketShouldFailInsteadOfReadingAsAMissingFile()
    {
        var objects = await _client!.ListObjectsV2Async(
            new ListObjectsV2Request { BucketName = Services.FilesContainer }
        );
        foreach (var item in objects.S3Objects ?? [])
        {
            await _client.DeleteObjectAsync(Services.FilesContainer, item.Key);
        }
        await _client.DeleteBucketAsync(Services.FilesContainer);

        try
        {
            await Should.ThrowAsync<AmazonS3Exception>(() => Store.OpenReadAsync("t/any"));
        }
        finally
        {
            await _client.PutBucketAsync(Services.FilesContainer);
        }
    }
}
