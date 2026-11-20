namespace BHMS_Backend.Shared;

public static class Services
{
    public const string WebApi = "webapi";

    public const string DatabaseServer = "dbserver";

    public const string Storage = "storage";

    /// <summary>
    /// PostgreSQL image for local and test containers. The major version must match the persistent
    /// development volume. A major upgrade is a deliberate migration, never a side effect of an Aspire
    /// update: PostgreSQL 18, for example, reports foreign-key RESTRICT violations as 23001, not 23503.
    /// </summary>
    public const string PostgresImageTag = "17.6";

    /// <summary>
    /// Aspire database resource name and connection-string name injected into consumers.
    /// </summary>
    public const string Database = "BHMS-BackendDb";

    /// <summary>
    /// Physical PostgreSQL database name. This is deliberately independent from the Aspire resource name.
    /// </summary>
    public const string DatabaseName = "bhms_backend";

    /// <summary>
    /// Canonical configuration path used by Web and test hosts.
    /// </summary>
    public const string DatabaseConnectionString = "ConnectionStrings:" + Database;

    /// <summary>
    /// Environment-variable form used by design-time and deployment tooling.
    /// </summary>
    public const string DatabaseConnectionStringEnvironmentVariable =
        "ConnectionStrings__" + Database;

    /// <summary>Aspire blob resource name and connection-string name injected into consumers.</summary>
    public const string Blobs = "blobs";

    /// <summary>Canonical configuration path of the blob service connection.</summary>
    public const string BlobsConnectionString = "ConnectionStrings:" + Blobs;

    /// <summary>The one private container that holds Tenant identity-document files.</summary>
    public const string TenantFilesContainer = "tenant-files";
}
