using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class AuditRouteTests
{
    [Test]
    public async Task AuditRoutesShouldBeAuthenticatedReadOnlyEndpoints()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );
        var source = factory.Services.GetService(typeof(EndpointDataSource)) as EndpointDataSource;
        source.ShouldNotBeNull();
        var routes = source
            .Endpoints.OfType<RouteEndpoint>()
            .Where(x => x.RoutePattern.RawText!.StartsWith("/api/v1/audit-events"))
            .ToArray();
        routes.Length.ShouldBe(4);
        routes.All(x => x.Metadata.GetMetadata<IAuthorizeData>() is not null).ShouldBeTrue();
        routes
            .All(x =>
                x.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.SequenceEqual(["GET"])
            )
            .ShouldBeTrue();

        foreach (var path in new[] { "", "/actors", "/filter-options", $"/{Guid.NewGuid()}" })
        {
            using var response = await client.GetAsync("/api/v1/audit-events" + path);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }
}
