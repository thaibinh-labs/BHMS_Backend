using BHMS_Backend.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class BuildingRouteTests
{
    [Test]
    public async Task BuildingRoutesShouldBeNestedAuthenticatedAndHaveNoDelete()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var dataSource =
            factory.Services.GetService(typeof(EndpointDataSource)) as EndpointDataSource;
        dataSource.ShouldNotBeNull();
        var routes = dataSource
            .Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.RoutePattern.RawText!.Contains("/buildings")
                && !endpoint.RoutePattern.RawText.Contains("/floors")
            )
            .ToArray();
        routes.Length.ShouldBe(6);
        routes
            .All(endpoint =>
                endpoint.RoutePattern.RawText!.StartsWith(
                    "/api/v1/properties/{propertyId:guid}/buildings"
                )
            )
            .ShouldBeTrue();
        routes
            .All(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null)
            .ShouldBeTrue();
        routes
            .Any(endpoint =>
                endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("DELETE")
            )
            .ShouldBeFalse();
        routes
            .Count(endpoint =>
                endpoint.RoutePattern.RawText!.EndsWith("/deactivate")
                || endpoint.RoutePattern.RawText!.EndsWith("/reactivate")
            )
            .ShouldBe(2);
        Buildings.RoutePrefix.ShouldBe("/api/v1/properties/{propertyId:guid}/buildings");
    }
}
