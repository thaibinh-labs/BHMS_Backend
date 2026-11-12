using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace BHMS_Backend.Web.FunctionalTests;

/// <summary>
/// Every endpoint states its authorization: API groups require an authenticated user by default,
/// and only the routes listed here opt out with AllowAnonymous. Adding one means adding it here.
/// </summary>
public sealed class EndpointAuthorizationTests
{
    private static readonly string[] s_anonymous =
    [
        "GET /",
        "GET /health",
        "GET /health/live",
        "GET /health/ready",
        "GET /openapi/{documentName}.json",
        // API reference UI; mapped only in Development or with OpenApi:Enabled.
        "GET /scalar/favicon.svg",
        "GET /scalar/scalar.aspnetcore.js",
        "GET /scalar/scalar.js",
        "GET /scalar/{documentName?}",
        "POST /api/v1/users/login",
        "POST /api/v1/users/refresh",
    ];

    [Test]
    public async Task OnlyAllowlistedEndpointsShouldBeAnonymous()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        _ = factory.Server;
        var source = (EndpointDataSource)factory.Services.GetService(typeof(EndpointDataSource))!;

        var anonymous = source
            .Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe)
            .Where(route => !route.Contains(" /__tests/", StringComparison.Ordinal))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

        anonymous.ShouldBe(s_anonymous.Order(StringComparer.Ordinal).ToArray());
    }

    [Test]
    public async Task EveryEndpointShouldRequireAuthorizationOrBeExplicitlyAnonymous()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        _ = factory.Server;
        var source = (EndpointDataSource)factory.Services.GetService(typeof(EndpointDataSource))!;

        var undeclared = source
            .Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
                && endpoint.Metadata.GetMetadata<IAuthorizeData>() is null
            )
            .Select(Describe)
            .Where(route => !route.Contains(" /__tests/", StringComparison.Ordinal))
            .ToArray();

        undeclared.ShouldBeEmpty();
    }

    [Test]
    public async Task UnknownRoutesShouldStayNotFoundForAnonymousCallers()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );

        using var response = await client.GetAsync("/api/v1/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint
            .Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()
            ?.HttpMethods;
        var method = methods is { Count: > 0 } ? string.Join(",", methods) : "GET";
        return $"{method} /{endpoint.RoutePattern.RawText!.TrimStart('/')}";
    }
}
