using System.Net;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.RateLimiting;

/// <summary>Which endpoints each limit covers, and the global floor.</summary>
public sealed class RateLimitCoverageTests
{
    private static IEnumerable<RouteEndpoint> ApiEndpoints() =>
        SharedWebHost
            .Factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.RoutePattern.RawText?.StartsWith("/__tests", StringComparison.Ordinal)
                != true
            );

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(',', endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])} "
        + endpoint.RoutePattern.RawText;

    [Test]
    public void EachNamedPolicyShouldCoverExactlyItsEndpoints()
    {
        const string Tenants = "/api/v1/properties/{propertyId:guid}/tenants";

        ApiEndpoints()
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>() is not null
            )
            .Select(endpoint =>
                $"{Describe(endpoint)} => {endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName}"
            )
            .ShouldBe(
                [
                    $"POST /api/v1/users/login => {RateLimitPolicies.Login}",
                    $"POST /api/v1/users/refresh => {RateLimitPolicies.Refresh}",
                    $"POST /api/v1/users/change-password => {RateLimitPolicies.CredentialChange}",
                    $"POST /api/v1/users/{{userId:guid}}/reset-password => {RateLimitPolicies.CredentialChange}",
                    $"POST {Tenants}/ => {RateLimitPolicies.SensitiveCreate}",
                    $"POST {Tenants}/search => {RateLimitPolicies.SensitiveSearch}",
                    $"POST /api/v1/tenants/search => {RateLimitPolicies.SensitiveSearch}",
                    $"PUT {Tenants}/{{tenantId:guid}}/attachments/{{side}} => {RateLimitPolicies.Upload}",
                    $"POST /api/v1/properties/{{propertyId:guid}}/contracts/{{contractId:guid}}/attachments => {RateLimitPolicies.Upload}",
                    $"POST /api/v1/reports/operational/summary => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/operational/rooms/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/operational/contracts/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/operational/occupants/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/summary => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/revenue-series => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/debt-breakdown => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/revenue/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/debt/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/reports/financial/deposits/search => {RateLimitPolicies.ReportRead}",
                    $"POST /api/v1/search/ => {RateLimitPolicies.SensitiveSearch}",
                ],
                ignoreOrder: true
            );
    }

    [Test]
    public void EveryAnonymousEndpointShouldNameAPolicyOrBeExempt() =>
        ApiEndpoints()
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                && endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>() is null
                && endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() is null
            )
            .Select(Describe)
            .ShouldBeEmpty();

    [Test]
    public async Task TheGlobalLimitShouldRejectAnAnonymousBurstButNeverAProbe()
    {
        using var factory = SharedWebHost.Factory.WithWebHostBuilder(builder =>
            builder
                .UseSetting("RateLimiting:Global:Anonymous:TokenLimit", "2")
                .UseSetting("RateLimiting:Global:Anonymous:TokensPerSecond", "1")
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var probe = await client.GetAsync("/health/live");
            probe.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }
        HttpResponseMessage response;
        var attempts = 0;
        do
        {
            response = await client.GetAsync("/__tests/localization/status/200");
        } while (response.StatusCode == HttpStatusCode.OK && ++attempts <= 10);

        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 60);
        }
    }
}
