using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BHMS_Backend.Web.FunctionalTests.Hosting;

public class ObservabilityContractTests
{
    private static readonly string[] SensitiveValues =
    [
        "Fake-Password-123!",
        "fake-access-token-value",
        "079999999999",
        "123 Sensitive Street",
        "data:image/png;base64,full-payment-proof",
        "identity-document-front.png",
    ];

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
    public async Task FailureShouldShareTraceIdAndNeverExportSensitiveValues()
    {
        _factory.LogSink.Clear();
        _factory.ProbeState.ActivityTraceId = null;

        var response = await _client.GetAsync("/__tests/observability/failure");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        using var problemDetails = JsonDocument.Parse(body);
        var problemTraceId = problemDetails.RootElement.GetProperty("traceId").GetString();
        problemTraceId.ShouldNotBeNullOrWhiteSpace();

        var useCaseLog = _factory.LogSink.Entries.Single(entry => entry.EventId.Id == 1001);
        var logTraceId = useCaseLog.Properties["TraceId"]?.ToString();

        logTraceId.ShouldBe(problemTraceId);
        _factory.ProbeState.ActivityTraceId.ShouldBe(problemTraceId);
        useCaseLog.Properties["WorkflowId"].ShouldBe("workflow-2026-0001");
        useCaseLog.Properties["Outcome"].ShouldBe("Failed");
        useCaseLog.Exception.ShouldBeNull();

        var exportedLogData = string.Join(
            Environment.NewLine,
            _factory.LogSink.Entries.Select(entry =>
                string.Join(
                    " | ",
                    entry.Message,
                    entry.Exception?.ToString() ?? string.Empty,
                    string.Join(
                        ";",
                        entry.Properties.Select(property => $"{property.Key}={property.Value}")
                    )
                )
            )
        );

        foreach (var sensitiveValue in SensitiveValues)
        {
            exportedLogData.ShouldNotContain(sensitiveValue, Case.Sensitive);
            body.ShouldNotContain(sensitiveValue, Case.Sensitive);
        }
    }
}
