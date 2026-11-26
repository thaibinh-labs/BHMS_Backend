using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Web.FunctionalTests.Errors;

public class ProblemDetailsContractTests
{
    private ProblemDetailsWebApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new ProblemDetailsWebApiFactory();
        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost"),
            }
        );
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task ValidationFailureShouldReturnFieldErrors()
    {
        var response = await _client.GetAsync("/__tests/errors/validation");
        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );

        var errors = document.RootElement.GetProperty("errors");
        errors.GetProperty("roomId").GetArrayLength().ShouldBe(2);
    }

    [Test]
    public async Task AnonymousRequestShouldReturnAuthenticationProblemDetails()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/users/logout", new { });

        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.Unauthorized,
            "authentication_required"
        );

        document.RootElement.TryGetProperty("errors", out _).ShouldBeFalse();
    }

    [Test]
    public async Task ForbiddenFailureShouldReturnProblemDetails()
    {
        var response = await _client.GetAsync("/__tests/errors/forbidden");

        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.Forbidden,
            "forbidden"
        );
    }

    [Test]
    public async Task HiddenResourceShouldUseTheSameNotFoundContractAsAnUnknownRoute()
    {
        var hiddenResponse = await _client.GetAsync("/__tests/errors/not-found");
        var unknownRouteResponse = await _client.GetAsync("/__tests/unknown-route");

        using var hiddenDocument = await AssertProblemDetails(
            hiddenResponse,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
        using var unknownRouteDocument = await AssertProblemDetails(
            unknownRouteResponse,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );

        var detail = hiddenDocument.RootElement.GetProperty("detail").GetString();
        detail.ShouldNotBeNull();
        detail.ShouldNotContain("Npgsql");
    }

    [TestCase("duplicate", "duplicate_resource")]
    [TestCase("lifecycle", "lifecycle_conflict")]
    public async Task BusinessConflictShouldReturnItsStableCode(string path, string expectedCode)
    {
        var response = await _client.GetAsync($"/__tests/errors/{path}");

        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.Conflict,
            expectedCode
        );

        document.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();
    }

    [Test]
    public async Task GenericConcurrencyErrorShouldSerializeAnExplicitCompatibilityVersion()
    {
        var response = await _client.GetAsync("/__tests/errors/concurrency");
        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.Conflict,
            "concurrency_conflict"
        );

        document.RootElement.GetProperty("currentVersion").GetString().ShouldBe("17");
    }

    [Test]
    public async Task UnexpectedFailureShouldNotExposeInternalDetails()
    {
        var response = await _client.GetAsync("/__tests/errors/unexpected");
        var body = await response.Content.ReadAsStringAsync();

        using var document = AssertProblemDetails(
            response,
            body,
            HttpStatusCode.InternalServerError,
            "unexpected_error"
        );

        body.ShouldNotContain("Npgsql", Case.Insensitive);
        body.ShouldNotContain("password", Case.Insensitive);
        body.ShouldNotContain("stack trace", Case.Insensitive);
        document.RootElement.TryGetProperty("detail", out _).ShouldBeFalse();

        // Handled exceptions are logged by type and trace id, without their message.
        var logged = _factory.LogSink.Entries.Where(entry => entry.EventId.Id == 3000).ToArray();
        logged.ShouldContain(entry => entry.Level == LogLevel.Error);
        logged.ShouldAllBe(entry =>
            !entry.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
            && entry.Exception == null
        );
    }

    [Test]
    public async Task OnlyTheDedicatedExceptionShouldMeanAuthenticationRequired()
    {
        using var unauthenticated = await _client.GetAsync("/__tests/errors/unauthenticated");
        unauthenticated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // An UnauthorizedAccessException from deep infrastructure is a server fault, not a sign-out.
        using var foreign = await _client.GetAsync("/__tests/errors/foreign-unauthorized");
        foreign.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Test]
    public async Task NonBadRequestBindingStatusesShouldBeKept()
    {
        using var response = await _client.GetAsync("/__tests/errors/payload-too-large");

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Test]
    public async Task BindingFailureShouldReturnSafeValidationProblemDetails()
    {
        using var response = await _client.GetAsync("/__tests/errors/binding");
        using var document = await AssertProblemDetails(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        document.RootElement.TryGetProperty("detail", out _).ShouldBeFalse();
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("Submitted secret");
    }

    private static async Task<JsonDocument> AssertProblemDetails(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode
    )
    {
        var body = await response.Content.ReadAsStringAsync();
        return AssertProblemDetails(response, body, expectedStatus, expectedCode);
    }

    private static JsonDocument AssertProblemDetails(
        HttpResponseMessage response,
        string body,
        HttpStatusCode expectedStatus,
        string expectedCode
    )
    {
        response.StatusCode.ShouldBe(expectedStatus);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.GetProperty("status").GetInt32().ShouldBe((int)expectedStatus);
        root.GetProperty("title").GetString().ShouldNotBeNullOrWhiteSpace();
        root.GetProperty("type").GetString().ShouldNotBeNullOrWhiteSpace();
        root.GetProperty("code").GetString().ShouldBe(expectedCode);
        root.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        return document;
    }
}
