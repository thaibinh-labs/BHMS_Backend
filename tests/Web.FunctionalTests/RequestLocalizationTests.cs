using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BHMS_Backend.Web.FunctionalTests;

internal sealed class LocalizationProbeState
{
    private readonly TaskCompletionSource _bothArrived = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private int _arrivals;

    internal async Task ArriveAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _arrivals) == 2)
        {
            _bothArrived.TrySetResult();
        }
        await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }
}

public sealed class RequestLocalizationTests
{
    [Test]
    public async Task BrowserLanguageShouldWorkWithTheExistingCorsAllowlist()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = CreateClient(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__tests/unknown-route");
        request.Headers.Add("Origin", ProblemDetailsWebApiFactory.AllowedOrigin);
        request.Headers.AcceptLanguage.ParseAdd("vi");
        using var response = await client.SendAsync(request);
        response
            .Headers.GetValues("Access-Control-Allow-Origin")
            .ShouldBe([ProblemDetailsWebApiFactory.AllowedOrigin]);
        response.Content.Headers.ContentLanguage.ShouldBe(["vi"]);
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/users/logout");
        preflight.Headers.Add("Origin", ProblemDetailsWebApiFactory.AllowedOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add(
            "Access-Control-Request-Headers",
            "authorization,content-type,x-correlation-id"
        );
        using var allowed = await client.SendAsync(preflight);
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        allowed
            .Headers.GetValues("Access-Control-Allow-Origin")
            .ShouldBe([ProblemDetailsWebApiFactory.AllowedOrigin]);
    }

    [TestCase(null, "en")]
    [TestCase("", "en")]
    [TestCase("vi", "vi")]
    [TestCase("VI-vn", "vi")]
    [TestCase("en-US", "en")]
    [TestCase("fr,vi;q=0.8,en;q=0.5", "vi")]
    [TestCase("vi;q=0.5,en;q=0.9", "en")]
    [TestCase("vi;q=0.8,en;q=0.8", "vi")]
    [TestCase("vi;q=0,en;q=0.5", "en")]
    [TestCase("vi;q=0,en;q=0", "en")]
    [TestCase("*", "en")]
    [TestCase("vi;q=invalid,en", "en")]
    [TestCase("fr,de,ja,vi", "vi")]
    [TestCase("fr-FR", "en")]
    [TestCase("not_a_valid_culture,vi", "en")]
    [TestCase("vi--VN,vi", "en")]
    public async Task HeadersShouldSelectOnlyUiLanguage(string? header, string expected)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = CreateClient(factory);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__tests/localization/culture?culture=en&ui-culture=en"
        );
        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", header);
        }
        request.Headers.TryAddWithoutValidation("Cookie", ".AspNetCore.Culture=c=en|uic=en");
        using var response = await client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentLanguage.ShouldBe([expected]);
        var data = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        data["before"]!.GetValue<string>().ShouldBe(expected);
        data["after"]!.GetValue<string>().ShouldBe(expected);
        data["dataCulture"]!.GetValue<string>().ShouldBe("");
        data["number"]!.GetValue<string>().ShouldBe("1234.5");
        data["message"]!
            .GetValue<string>()
            .ShouldBe(
                expected == "en"
                    ? "The resource changed concurrently. Reload and retry."
                    : "Dữ liệu đã thay đổi đồng thời. Hãy tải lại rồi thử lại."
            );
    }

    [Test]
    public async Task OverlappingRequestsShouldNotShareCultureAcrossAwaits()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = CreateClient(factory);
        var previous = CultureInfo.CurrentUICulture;
        var tasks = new[] { "vi", "en" }.Select(async language =>
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                "/__tests/localization/culture?overlap=true"
            );
            request.Headers.AcceptLanguage.ParseAdd(language);
            using var response = await client.SendAsync(request);
            response.Content.Headers.ContentLanguage.ShouldBe([language]);
            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            body["before"]!.GetValue<string>().ShouldBe(language);
            body["after"]!.GetValue<string>().ShouldBe(language);
            body["message"]!
                .GetValue<string>()
                .ShouldBe(
                    language == "en"
                        ? "The resource changed concurrently. Reload and retry."
                        : "Dữ liệu đã thay đổi đồng thời. Hãy tải lại rồi thử lại."
                );
        });
        await Task.WhenAll(tasks);
        CultureInfo.CurrentUICulture.ShouldBe(previous);
    }

    [Test]
    public async Task HeaderBoundsAndPhysicalValuesShouldHaveSafeDefaults()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = CreateClient(factory);
        foreach (
            var (values, expected) in new (string[], string)[]
            {
                (["fr;q=0.9", "vi;q=0.8", "en;q=0.5"], "vi"),
                ([new string('x', 4097)], "en"),
                ([string.Join(',', Enumerable.Repeat("vi", 17))], "en"),
            }
        )
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                "/__tests/localization/culture"
            );
            request.Headers.TryAddWithoutValidation("Accept-Language", values);
            using var response = await client.SendAsync(request);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Content.Headers.ContentLanguage.ShouldBe([expected]);
        }
    }

    internal static HttpClient CreateClient(ProblemDetailsWebApiFactory factory) =>
        factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
}
