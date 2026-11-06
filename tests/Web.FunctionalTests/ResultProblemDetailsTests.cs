using System.Net;
using System.Text.Json.Nodes;
using Ardalis.GuardClauses;
using BHMS_Backend.Application.Common.Results;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class ResultProblemDetailsTests
{
    private ProblemDetailsWebApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        _factory = new ProblemDetailsWebApiFactory();
        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [TestCase("validation", HttpStatusCode.BadRequest)]
    [TestCase("unauthenticated", HttpStatusCode.Unauthorized)]
    [TestCase("forbidden", HttpStatusCode.Forbidden)]
    [TestCase("not-found", HttpStatusCode.NotFound)]
    [TestCase("duplicate", HttpStatusCode.Conflict)]
    [TestCase("lifecycle", HttpStatusCode.Conflict)]
    [TestCase("concurrency", HttpStatusCode.Conflict)]
    [TestCase("concurrency-without-version", HttpStatusCode.Conflict)]
    public async Task TypedRejectionsShouldPreservePublicCodesWithoutExposingAuditMetadata(
        string path,
        HttpStatusCode status
    )
    {
        using var outcome = await _client.GetAsync($"/__tests/results/{path}");
        outcome.StatusCode.ShouldBe(status);
        outcome.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await outcome.Content.ReadAsStringAsync();
        var actual = JsonNode.Parse(body)!.AsObject();
        actual["traceId"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
        actual["code"]!
            .GetValue<string>()
            .ShouldBe(
                path switch
                {
                    "validation" => "validation_failed",
                    "unauthenticated" => "authentication_required",
                    "forbidden" => "forbidden",
                    "not-found" => "resource_not_found",
                    "duplicate" => "duplicate_resource",
                    "lifecycle" => "lifecycle_conflict",
                    _ => "concurrency_conflict",
                }
            );
        if (path == "concurrency")
        {
            actual["currentVersion"]!.GetValue<string>().ShouldBe("17");
        }
        else
        {
            actual.ContainsKey("currentVersion").ShouldBeFalse();
        }

        if (path == "validation")
        {
            actual["errors"]!["roomId"]!.AsArray().Count.ShouldBe(2);
        }

        body.ShouldNotContain("internal.audit.marker");
        body.ShouldNotContain("denialReasonCode");
        body.ShouldNotContain("safeMessage");
        body.ShouldNotContain("isSuccess");
        body.ShouldNotContain("isFailure");
        body.ShouldNotContain("credential-value-that-must-stay-private");
    }

    [TestCase("validation", "One or more validation errors occurred.")]
    [TestCase("unauthenticated", "Authentication is required.")]
    [TestCase("forbidden", "Access to this resource is forbidden.")]
    [TestCase("not-found", "The specified resource was not found.")]
    [TestCase("duplicate", "The request conflicts with the current resource state.")]
    [TestCase("lifecycle", "The request conflicts with the current resource state.")]
    [TestCase("concurrency", "The request conflicts with the current resource state.")]
    public async Task TypedRejectionsShouldUseOwnedGenericTitles(string path, string expectedTitle)
    {
        using var response = await _client.GetAsync($"/__tests/results/{path}");
        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        actual["title"]!.GetValue<string>().ShouldBe(expectedTitle);
    }

    [TestCase("duplicate", "A resource with the same business key already exists.")]
    [TestCase("lifecycle", "The requested lifecycle transition is not allowed.")]
    [TestCase("concurrency", "The resource changed after it was loaded.")]
    [TestCase(
        "concurrency-without-version",
        "The resource changed concurrently. Reload and retry."
    )]
    public async Task TypedConflictDetailsShouldPreserveTheSafeEnglishBaseline(
        string path,
        string expectedDetail
    )
    {
        using var response = await _client.GetAsync($"/__tests/results/{path}");
        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        actual["detail"]!.GetValue<string>().ShouldBe(expectedDetail);
    }

    internal static ApplicationError CreateError(string path)
    {
        const string auditReason = "internal.audit.marker";
        return path switch
        {
            "validation" => new ApplicationError(
                ApplicationErrorKind.Validation,
                fieldErrors: new Dictionary<string, string[]>
                {
                    ["roomId"] = ["Room ID is required.", "Room ID must be valid."],
                },
                denialReasonCode: auditReason
            ),
            "unauthenticated" => new ApplicationError(
                ApplicationErrorKind.Unauthenticated,
                "credential-value-that-must-stay-private",
                denialReasonCode: auditReason
            ),
            "forbidden" => new ApplicationError(
                ApplicationErrorKind.Forbidden,
                "credential-value-that-must-stay-private",
                denialReasonCode: auditReason
            ),
            "not-found" => new ApplicationError(
                ApplicationErrorKind.NotFound,
                new NotFoundException("Room", "hidden").Message,
                denialReasonCode: auditReason
            ),
            "duplicate" => new ApplicationError(
                ApplicationErrorKind.Duplicate,
                "A resource with the same business key already exists.",
                denialReasonCode: auditReason
            ),
            "lifecycle" => new ApplicationError(
                ApplicationErrorKind.Lifecycle,
                "The requested lifecycle transition is not allowed.",
                denialReasonCode: auditReason
            ),
            "concurrency" => new ApplicationError(
                ApplicationErrorKind.Concurrency,
                "The resource changed after it was loaded.",
                currentVersion: "17",
                denialReasonCode: auditReason
            ),
            "concurrency-without-version" => ApplicationErrors.Concurrency(
                "The resource changed concurrently. Reload and retry.",
                denialReason: auditReason
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };
    }
}
