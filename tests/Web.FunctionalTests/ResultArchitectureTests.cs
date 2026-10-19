using System.Reflection;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Web.Endpoints;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class ResultArchitectureTests
{
    [Test]
    public void EveryApplicationRequestShouldReturnTheSharedOutcomeContract()
    {
        var requests = typeof(CreatePropertyCommand)
            .Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
            .ToArray();
        requests.ShouldNotBeEmpty();
        foreach (var request in requests)
        {
            request.GetInterfaces().Count(IsRequest).ShouldBe(1, request.FullName);
            var response = request.GetInterfaces().Single(IsRequest).GetGenericArguments()[0];
            typeof(IApplicationResult).IsAssignableFrom(response).ShouldBeTrue(request.FullName);
        }
    }

    [Test]
    public void ApplicationShouldNotRetainLegacyOutcomeOrExceptionBridgeTypes()
    {
        var assembly = typeof(CreatePropertyCommand).Assembly;
        assembly.GetType("BHMS_Backend.Application.Common.Models.Result").ShouldBeNull();
        assembly
            .GetType("BHMS_Backend.Application.Common.Behaviours.ResultCompatibilityBehaviour`2")
            .ShouldBeNull();
        assembly
            .GetTypes()
            .ShouldNotContain(type =>
                type.Namespace == "BHMS_Backend.Application.Common.Exceptions"
            );
    }

    [Test]
    public async Task BusinessSuccessMetadataShouldContainOnlyWebOwnedPayloads()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var endpoints = factory
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.RoutePattern.RawText?.StartsWith("/api/v1", StringComparison.Ordinal)
                == true
            )
            .Where(endpoint => !IsFrameworkIdentity(endpoint.RoutePattern.RawText!))
            .ToArray();
        endpoints.ShouldNotBeEmpty();
        foreach (var endpoint in endpoints)
        {
            foreach (
                var metadata in endpoint
                    .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                    .Where(metadata => metadata.StatusCode is >= 200 and < 300)
            )
            {
                if (metadata.Type is { } type && type != typeof(void))
                {
                    AssertWebContract(type);
                }
            }
        }
    }

    [Test]
    public void BusinessRequestModelsShouldBelongToWeb()
    {
        var groups = new[]
        {
            typeof(Properties),
            typeof(Buildings),
            typeof(Floors),
            typeof(UserAccounts),
            typeof(AccessAdministration),
            typeof(AuditEvents),
        };
        var parameters = groups
            .SelectMany(group => group.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .SelectMany(method => method.GetParameters())
            .Where(parameter =>
                parameter
                    .GetCustomAttributes()
                    .Any(attribute =>
                        attribute is AsParametersAttribute
                        || attribute is Microsoft.AspNetCore.Mvc.FromBodyAttribute
                    )
            )
            .ToArray();
        parameters.ShouldNotBeEmpty();
        foreach (var parameter in parameters)
        {
            AssertWebContract(parameter.ParameterType);
        }
    }

    private static bool IsRequest(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRequest<>);

    private static bool IsFrameworkIdentity(string route) =>
        route
            is "/api/v1/users/login"
                or "/api/v1/users/refresh"
                or "/api/v1/users/me"
                or "/api/v1/users/logout";

    private static void AssertWebContract(Type type)
    {
        if (type.IsArray)
        {
            AssertWebContract(type.GetElementType()!);
            return;
        }
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                AssertWebContract(argument);
            }
        }

        if (type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            return;
        }

        type.Namespace!.StartsWith("BHMS_Backend.Web", StringComparison.Ordinal)
            .ShouldBeTrue(type.FullName);
        foreach (var property in type.GetProperties())
        {
            AssertWebContract(property.PropertyType);
        }
    }
}
