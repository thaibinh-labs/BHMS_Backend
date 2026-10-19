using System.Net;
using System.Net.Http.Json;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class WebSmokeTests : TestBase
{
    [Test]
    public async Task ReadinessEndpointShouldConfirmApplicationAndDatabaseStarted()
    {
        var response = await FunctionalTestSetup.Client.GetAsync("/health/ready");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    [Test]
    public async Task ProtectedEndpointShouldRejectAnonymousRequest()
    {
        var response = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/logout",
            new { }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
