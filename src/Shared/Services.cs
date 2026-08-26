namespace BHMS_Backend.Shared;

public static class Services
{
    /// <summary>
    /// The name of the Web Frontend service.
    /// This service is responsible for hosting the frontend application.
    /// </summary>
    public const string WebFrontend = "webfrontend";

    /// <summary>
    /// The name of the Web API service.
    /// This service is responsible for hosting the Web API application.
    /// </summary>
    public const string WebApi = "webapi";

    /// <summary>
    /// Aspire resource name for the PostgreSQL server.
    /// </summary>
    public const string DatabaseServer = "dbserver";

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
}
