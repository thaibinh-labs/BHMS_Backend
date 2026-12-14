namespace BHMS_Backend.Infrastructure.Storage;

public sealed class S3FileStoreOptions
{
    public const string SectionName = "FileStorage:S3";

    public string ServiceUrl { get; init; } = string.Empty;

    public string Region { get; init; } = string.Empty;

    public string AccessKeyId { get; init; } = string.Empty;

    public string SecretAccessKey { get; init; } = string.Empty;

    /// <summary>Plain HTTP passes only for a loopback host, so nothing crosses a network unencrypted.</summary>
    public static bool AreValid(S3FileStoreOptions options) =>
        Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback))
        && !string.IsNullOrWhiteSpace(options.Region)
        && !string.IsNullOrWhiteSpace(options.AccessKeyId)
        && !string.IsNullOrWhiteSpace(options.SecretAccessKey);
}
