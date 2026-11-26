using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.FunctionalTests.RateLimiting;

public sealed class RateLimitingTests
{
    [Test]
    public void APolicyWithoutConfigurationShouldKeepItsDefault()
    {
        var limit = new RateLimitingOptions().For(RateLimitPolicies.Login);

        (limit.PermitLimit, limit.WindowSeconds).ShouldBe((10, 60));
    }

    [TestCase("logn", 5, 60)]
    [TestCase(RateLimitPolicies.Login, 0, 60)]
    [TestCase(RateLimitPolicies.Login, 5, 0)]
    public void AnUnknownNameOrALimitBelowOneShouldBeInvalid(
        string policy,
        int permits,
        int seconds
    )
    {
        var options = new RateLimitingOptions();
        options.Policies[policy] = new PolicyLimit
        {
            PermitLimit = permits,
            WindowSeconds = seconds,
        };

        RateLimitingOptions.AreValid(options).ShouldBeFalse();
    }

    [Test]
    public void AMisspelledPolicyShouldStopTheHostFromStarting()
    {
        using var factory = new ProblemDetailsWebApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:Policies:logn:PermitLimit", "5")
        );

        Should.Throw<OptionsValidationException>(() => factory.CreateClient());
    }

    [Test]
    public async Task AConfiguredLimitShouldReplaceTheDefault()
    {
        using var factory = new ProblemDetailsWebApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:Policies:login:PermitLimit", "2")
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var allowed = await client.GetAsync("/__tests/localization/limited");
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        using var rejected = await client.GetAsync("/__tests/localization/limited");

        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.ShouldNotBeNull();
        var problem = await rejected.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        problem!["code"].ToString().ShouldBe("http_error");
    }

    [Test]
    public async Task APerUserPolicyShouldStillTellTheClientWhenToRetry()
    {
        using var client = SharedWebHost.Factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );
        HttpResponseMessage response;
        var attempts = 0;
        do
        {
            response = await client.GetAsync("/__tests/localization/user-limited");
        } while (response.StatusCode == HttpStatusCode.OK && ++attempts <= 10);

        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 60);
        }
    }

    [Test]
    public void SignedInRequestsShouldCountPerUserAndAnonymousOnesPerAddress()
    {
        var anonymous = new DefaultHttpContext();
        anonymous.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        var signedIn = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "test")
            ),
        };
        signedIn.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");

        RateLimitPartitions.ByUser(anonymous).ShouldBe("ip:203.0.113.7");
        RateLimitPartitions.ByUser(signedIn).ShouldBe("user:user-1");
        RateLimitPartitions.ByIp(signedIn).ShouldBe("ip:203.0.113.7");
        RateLimitPartitions.ByIp(new DefaultHttpContext()).ShouldBe("ip:unknown");
    }
}
