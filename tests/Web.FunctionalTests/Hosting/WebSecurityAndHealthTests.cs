using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BHMS_Backend.Web.FunctionalTests.Hosting;

public class WebSecurityAndHealthTests
{
    private ProblemDetailsWebApiFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new ProblemDetailsWebApiFactory();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _factory.DisposeAsync();
    }

    [TestCase("/openapi/v1.json")]
    [TestCase("/scalar")]
    [TestCase("/")]
    public async Task ApiReferenceShouldBeHiddenInProductionByDefault(string path)
    {
        await using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("OpenApi:Enabled", "false")
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost"),
            }
        );

        using var response = await client.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task IdentityRateLimitShouldCountForwardedClientsSeparately()
    {
        // The framework reads this variable while the host is created.
        Environment.SetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true");
        try
        {
            await using var factory = new ProblemDetailsWebApiFactory();
            using var client = factory.CreateClient(
                new WebApplicationFactoryClientOptions
                {
                    BaseAddress = new Uri("https://localhost"),
                }
            );

            async Task<HttpStatusCode> SendAsync(string clientIp)
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    "/__tests/localization/limited"
                );
                request.Headers.Add("X-Forwarded-For", clientIp);
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            }

            for (var attempt = 0; attempt < 10; attempt++)
            {
                (await SendAsync("203.0.113.1")).ShouldBe(HttpStatusCode.OK);
            }

            (await SendAsync("203.0.113.1")).ShouldBe(HttpStatusCode.TooManyRequests);
            (await SendAsync("203.0.113.2")).ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED", null);
        }
    }

    [Test]
    public async Task RefreshShouldHaveItsOwnLimitAndRejectionsShouldSendRetryAfter()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var allowed = await client.GetAsync("/__tests/localization/limited");
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var rejected = await client.GetAsync("/__tests/localization/limited");
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter?.Delta.ShouldNotBeNull();
        rejected.Headers.RetryAfter!.Delta!.Value.ShouldBeInRange(
            TimeSpan.FromSeconds(1),
            TimeSpan.FromMinutes(1)
        );

        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var refresh = await client.GetAsync("/__tests/localization/refresh-limited");
            refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var refreshRejected = await client.GetAsync("/__tests/localization/refresh-limited");
        refreshRejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refreshRejected.Headers.RetryAfter.ShouldNotBeNull();
    }

    [Test]
    public async Task PublicRegistrationShouldNotBeMapped()
    {
        using var client = CreateHttpsClient();

        using var response = await client.PostAsJsonAsync(
            "/api/Users/register",
            new { Email = "anonymous@local", Password = "NotARealSecret1234!" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task AuditMutationEndpointsShouldNotBeMapped()
    {
        using var client = CreateHttpsClient();
        var auditId = Guid.NewGuid();

        using var updateResponse = await client.PutAsJsonAsync(
            $"/api/AuditEvents/{auditId}",
            new { Outcome = "Changed" }
        );
        using var deleteResponse = await client.DeleteAsync($"/api/AuditEvents/{auditId}");

        updateResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        deleteResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task AllowedOriginShouldReceiveOnlyTheConfiguredCorsSurface()
    {
        using var client = CreateHttpsClient();
        using var request = CreatePreflight(
            ProblemDetailsWebApiFactory.AllowedOrigin,
            HttpMethod.Post
        );

        using var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response
            .Headers.GetValues("Access-Control-Allow-Origin")
            .ShouldHaveSingleItem()
            .ShouldBe(ProblemDetailsWebApiFactory.AllowedOrigin);
        response
            .Headers.GetValues("Access-Control-Allow-Methods")
            .ShouldHaveSingleItem()
            .ShouldBe("GET,POST,PUT,DELETE");
        response
            .Headers.GetValues("Access-Control-Allow-Headers")
            .ShouldHaveSingleItem()
            .ShouldBe(
                "authorization,content-type,x-correlation-id,idempotency-key",
                StringCompareShould.IgnoreCase
            );
    }

    [Test]
    public async Task ViteDevelopmentOriginShouldAllowAuthenticatedGetAndPostRequests()
    {
        using var client = CreateHttpsClient();

        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post })
        {
            using var request = CreatePreflight(
                ProblemDetailsWebApiFactory.ViteDevelopmentOrigin,
                method
            );
            using var response = await client.SendAsync(request);

            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            response
                .Headers.GetValues("Access-Control-Allow-Origin")
                .ShouldHaveSingleItem()
                .ShouldBe(ProblemDetailsWebApiFactory.ViteDevelopmentOrigin);
            response
                .Headers.GetValues("Access-Control-Allow-Methods")
                .ShouldHaveSingleItem()
                .ShouldBe("GET,POST,PUT,DELETE");
            response
                .Headers.GetValues("Access-Control-Allow-Headers")
                .ShouldHaveSingleItem()
                .ShouldBe(
                    "authorization,content-type,x-correlation-id,idempotency-key",
                    StringCompareShould.IgnoreCase
                );
        }
    }

    [Test]
    public async Task AllowedOriginShouldReadRateLimitReplayAndLanguageHeaders()
    {
        using var client = CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", ProblemDetailsWebApiFactory.AllowedOrigin);

        using var response = await client.SendAsync(request);

        response
            .Headers.GetValues("Access-Control-Expose-Headers")
            .ShouldHaveSingleItem()
            .ShouldBe("Retry-After,Location,Content-Language", StringCompareShould.IgnoreCase);
    }

    [Test]
    public async Task UnknownOriginShouldNotReceiveCorsHeaders()
    {
        using var client = CreateHttpsClient();
        using var request = CreatePreflight("https://unknown.example", HttpMethod.Post);

        using var response = await client.SendAsync(request);

        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
        response.Headers.Contains("Access-Control-Allow-Methods").ShouldBeFalse();
        response.Headers.Contains("Access-Control-Allow-Headers").ShouldBeFalse();
    }

    [Test]
    public async Task UnlistedMethodShouldNotReceiveCorsHeaders()
    {
        using var client = CreateHttpsClient();
        using var request = CreatePreflight(
            ProblemDetailsWebApiFactory.AllowedOrigin,
            HttpMethod.Patch
        );

        using var response = await client.SendAsync(request);

        response
            .Headers.GetValues("Access-Control-Allow-Origin")
            .ShouldHaveSingleItem()
            .ShouldBe(ProblemDetailsWebApiFactory.AllowedOrigin);
        response
            .Headers.GetValues("Access-Control-Allow-Methods")
            .ShouldHaveSingleItem()
            .ShouldNotContain(HttpMethod.Patch.Method);
    }

    [Test]
    public async Task HttpRequestShouldRedirectToHttps()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("http://api.bhms.test"),
            }
        );

        using var response = await client.GetAsync("/health/live");

        response.StatusCode.ShouldBe(HttpStatusCode.TemporaryRedirect);
        response.Headers.Location.ShouldNotBeNull();
        response.Headers.Location.Scheme.ShouldBe(Uri.UriSchemeHttps);
        response.Headers.Location.AbsolutePath.ShouldBe("/health/live");
    }

    [Test]
    public async Task ProductionHttpsResponseShouldIncludeHsts()
    {
        using var client = CreateHttpsClient();

        using var response = await client.GetAsync("/health/live");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Strict-Transport-Security").ShouldBeTrue();
    }

    [Test]
    public async Task DatabaseFailureShouldOnlyFailReadiness()
    {
        using var client = CreateHttpsClient();
        var stopwatch = Stopwatch.StartNew();

        using var readiness = await client.GetAsync("/health/ready");
        using var liveness = await client.GetAsync("/health/live");
        stopwatch.Stop();

        readiness.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await readiness.Content.ReadAsStringAsync()).ShouldBe("Unhealthy");
        liveness.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await liveness.Content.ReadAsStringAsync()).ShouldBe("Healthy");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    private HttpClient CreateHttpsClient()
    {
        return _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://api.bhms.test"),
            }
        );
    }

    private static HttpRequestMessage CreatePreflight(string origin, HttpMethod method)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Options,
            "/api/Users/login?useCookies=false"
        );
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method.Method);
        request.Headers.Add(
            "Access-Control-Request-Headers",
            "authorization,content-type,x-correlation-id,idempotency-key"
        );
        return request;
    }
}
