using System.Reflection;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Requests;

/// <summary>The replay check compares the request body, wherever the body type lives.</summary>
public sealed class IdempotencyIntentTests
{
    private sealed record LocalBody(string Name);

    private sealed class FakeContext(HttpContext httpContext, params object?[] arguments)
        : EndpointFilterInvocationContext
    {
        public override HttpContext HttpContext { get; } = httpContext;

        public override IList<object?> Arguments { get; } = arguments;

        public override T GetArgument<T>(int index) => (T)Arguments[index]!;
    }

    private static string Intent(Type? bodyType, params object?[] arguments)
    {
        var metadata = bodyType is null
            ? new EndpointMetadataCollection()
            : new EndpointMetadataCollection(new AcceptsMetadata(["application/json"], bodyType));
        var http = new DefaultHttpContext();
        http.SetEndpoint(
            new RouteEndpoint(
                _ => Task.CompletedTask,
                RoutePatternFactory.Parse("/things"),
                0,
                metadata,
                "things"
            )
        );
        http.Request.Method = "POST";

        return IdempotencyFilter.CanonicalIntent(new FakeContext(http, arguments));
    }

    [Test]
    public void TheBodyShouldCountWhateverNamespaceItsTypeIsIn()
    {
        var decoy = new PropertyStatusRequest(false, "Reason", 1);

        var first = Intent(typeof(LocalBody), decoy, new LocalBody("One"));
        var second = Intent(typeof(LocalBody), decoy, new LocalBody("Two"));

        first.ShouldContain("One");
        first.ShouldNotContain("Reason");
        first.ShouldNotBe(second);
    }

    [Test]
    public void EveryCreateEndpointShouldExposeItsBodyTypeToTheFilter()
    {
        var creates = SharedWebHost
            .Factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .Select(endpoint =>
                (Endpoint: endpoint, Handler: endpoint.Metadata.GetMetadata<MethodInfo>())
            )
            .Where(item => item.Handler is not null)
            .SelectMany(item =>
                item.Handler!.GetParameters()
                    .Where(parameter =>
                        parameter.ParameterType.Namespace == typeof(CreateRoomRequest).Namespace
                        && (
                            parameter.ParameterType.Name.StartsWith(
                                "Create",
                                StringComparison.Ordinal
                            )
                            || parameter.ParameterType == typeof(RecordDepositRequest)
                        )
                    )
                    .Select(parameter => (item.Endpoint, parameter.ParameterType))
            )
            .ToArray();
        creates.Length.ShouldBeGreaterThanOrEqualTo(9);

        creates
            .Where(item =>
                item.Endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType
                != item.ParameterType
            )
            .Select(item => item.ParameterType.Name)
            .ShouldBeEmpty();
    }

    [Test]
    public void ARequestWithoutABodyShouldHaveNoBodyPart() =>
        Intent(null, new PropertyStatusRequest(false, "Reason", 1)).ShouldEndWith("\n");
}
