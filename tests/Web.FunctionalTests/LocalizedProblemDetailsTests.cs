using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class LocalizedProblemDetailsTests
{
    [Test]
    public async Task StartedResponseShouldNotInvokeAWriterOrChangeItsStatus()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature { StatusCode = 202 });
        await ApiProblemDetailsDefaults.WriteAsync(
            context,
            new ProblemDetails { Status = 500 },
            new UnusedProblemDetailsService()
        );
        context.Response.StatusCode.ShouldBe(202);
    }

    [TestCase("/__tests/results/duplicate")]
    [TestCase("/__tests/errors/unexpected")]
    [TestCase("/__tests/localization/status/405")]
    [TestCase("/__tests/localization/status/415")]
    public async Task LanguageShouldNotChangeTypeUrisOrFieldShapes(string path)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        using var englishResponse = await client.GetAsync(path);
        var english = JsonNode.Parse(await englishResponse.Content.ReadAsStringAsync())!.AsObject();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        using var vietnameseResponse = await client.GetAsync(path);
        var vietnamese = JsonNode
            .Parse(await vietnameseResponse.Content.ReadAsStringAsync())!
            .AsObject();
        vietnamese
            .Select(property => property.Key)
            .ShouldBe(english.Select(property => property.Key));
        vietnamese["type"]!.GetValue<string>().ShouldBe(english["type"]!.GetValue<string>());
        vietnamese["code"]!.GetValue<string>().ShouldBe(english["code"]!.GetValue<string>());
        vietnameseResponse.StatusCode.ShouldBe(englishResponse.StatusCode);
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class UnusedProblemDetailsService : IProblemDetailsService
    {
        public ValueTask WriteAsync(ProblemDetailsContext context) =>
            throw new InvalidOperationException("Writer must not run.");

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context) =>
            throw new InvalidOperationException("Writer must not run.");
    }

    [TestCase(
        "/__tests/results/validation",
        400,
        "validation_failed",
        "Một hoặc nhiều thông tin không hợp lệ."
    )]
    [TestCase(
        "/__tests/results/unauthenticated",
        401,
        "authentication_required",
        "Cần xác thực để tiếp tục."
    )]
    [TestCase(
        "/__tests/results/forbidden",
        403,
        "forbidden",
        "Không có quyền truy cập tài nguyên này."
    )]
    [TestCase(
        "/__tests/results/not-found",
        404,
        "resource_not_found",
        "Không tìm thấy tài nguyên được yêu cầu."
    )]
    [TestCase(
        "/__tests/results/duplicate",
        409,
        "duplicate_resource",
        "Yêu cầu xung đột với trạng thái hiện tại của tài nguyên."
    )]
    [TestCase(
        "/__tests/results/lifecycle",
        409,
        "lifecycle_conflict",
        "Yêu cầu xung đột với trạng thái hiện tại của tài nguyên."
    )]
    [TestCase(
        "/__tests/results/concurrency-without-version",
        409,
        "concurrency_conflict",
        "Yêu cầu xung đột với trạng thái hiện tại của tài nguyên."
    )]
    [TestCase(
        "/__tests/errors/unexpected",
        500,
        "unexpected_error",
        "Đã xảy ra lỗi ngoài dự kiến."
    )]
    [TestCase(
        "/__tests/errors/binding",
        400,
        "validation_failed",
        "Một hoặc nhiều thông tin không hợp lệ."
    )]
    [TestCase(
        "/__tests/unknown-route",
        404,
        "resource_not_found",
        "Không tìm thấy tài nguyên được yêu cầu."
    )]
    [TestCase(
        "/__tests/localization/protected",
        401,
        "authentication_required",
        "Cần xác thực để tiếp tục."
    )]
    [TestCase(
        "/__tests/localization/forbid",
        403,
        "forbidden",
        "Không có quyền truy cập tài nguyên này."
    )]
    [TestCase(
        "/__tests/localization/status/405",
        405,
        "http_error",
        "Phương thức HTTP không được phép sử dụng cho tài nguyên này."
    )]
    [TestCase(
        "/__tests/localization/status/415",
        415,
        "http_error",
        "Định dạng nội dung yêu cầu không được hỗ trợ."
    )]
    [TestCase("/__tests/localization/status/429", 429, "http_error", "Có quá nhiều yêu cầu.")]
    [TestCase(
        "/__tests/localization/status/418",
        418,
        "http_error",
        "Không thể hoàn tất yêu cầu với mã trạng thái HTTP 418."
    )]
    public async Task VietnameseErrorsShouldKeepTheirMachineContracts(
        string path,
        int status,
        string code,
        string title
    )
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN");
        using var response = await client.GetAsync(path);
        response.StatusCode.ShouldBe((HttpStatusCode)status);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        response.Content.Headers.ContentLanguage.ShouldBe(["vi"]);
        response.Headers.Vary.ShouldContain("Accept-Language");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var text = await response.Content.ReadAsStringAsync();
        var body = JsonNode.Parse(text)!;
        body["title"]!.GetValue<string>().ShouldBe(title);
        body["code"]!.GetValue<string>().ShouldBe(code);
        body["status"]!.GetValue<int>().ShouldBe(status);
        body["traceId"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
        body["type"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
        body.AsObject().ContainsKey("currentVersion").ShouldBeFalse();
        foreach (
            var forbidden in new[]
            {
                "Npgsql",
                "do-not-leak",
                "Submitted secret",
                "denialReasonCode",
                "internal.audit.marker",
            }
        )
        {
            text.ShouldNotContain(forbidden);
        }
        if (path.Contains("status/", StringComparison.Ordinal))
        {
            response.Headers.Vary.ShouldContain("Origin");
            response.Headers.CacheControl.Private.ShouldBeTrue();
            response.Headers.GetValues("X-Synthetic").ShouldBe(["preserved"]);
        }
        if (path == "/__tests/localization/protected")
        {
            response.Headers.WwwAuthenticate.ShouldNotBeEmpty();
        }
    }

    [Test]
    public async Task ValidationFieldsShouldUseTranslatedMessagesWithoutChangingPaths()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        using var response = await client.PostAsJsonAsync(
            "/__tests/localization/validate",
            new
            {
                Code = "",
                Name = "",
                Address = (string?)null,
                Description = (string?)null,
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["errors"]!["code"]![0]!.GetValue<string>().ShouldBe("Mã là bắt buộc.");
        body["errors"]!["name"]![0]!.GetValue<string>().ShouldBe("Tên là bắt buộc.");
        body["errors"]!
            .AsObject()
            .Select(item => item.Key)
            .ShouldBe(["code", "name"], ignoreOrder: true);
    }

    [TestCase("/__tests/localization/status/404")]
    [TestCase("/__tests/errors/unexpected")]
    [TestCase("/__tests/localization/protected")]
    [TestCase("/__tests/localization/forbid")]
    public async Task RejectedJsonWriterShouldUseSafeLocalizedPlaintext(string path)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/xml");
        using var response = await client.GetAsync(path);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
        response.Content.Headers.ContentLanguage.ShouldBe(["vi"]);
        var text = await response.Content.ReadAsStringAsync();
        text.ShouldNotContain("Npgsql");
        text.ShouldNotContain("do-not-leak");
        text.ShouldNotContain("<");
        text.ShouldBe(
            path.Contains("unexpected", StringComparison.Ordinal) ? "Đã xảy ra lỗi ngoài dự kiến."
            : path.Contains("protected", StringComparison.Ordinal) ? "Cần xác thực để tiếp tục."
            : path.Contains("forbid", StringComparison.Ordinal)
                ? "Không có quyền truy cập tài nguyên này."
            : "Không tìm thấy tài nguyên được yêu cầu."
        );
    }

    [Test]
    public async Task HeadAndExistingBodiesShouldNotBeReplaced()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        using var head = await client.SendAsync(
            new HttpRequestMessage(HttpMethod.Head, "/__tests/localization/status/404")
        );
        head.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await head.Content.ReadAsStringAsync()).ShouldBeEmpty();
        head.Content.Headers.ContentLanguage.ShouldBe(["vi"]);
        using var existing = await client.GetAsync("/__tests/localization/existing");
        (await existing.Content.ReadAsStringAsync()).ShouldBe("existing response");
    }

    [Test]
    public async Task RealLimiterAndRefreshChallengeShouldRetainTheirStatusAndLanguage()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        for (var index = 0; index < 10; index++)
        {
            using var allowed = await client.GetAsync("/__tests/localization/limited");
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        using var rejected = await client.GetAsync("/__tests/localization/limited");
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        JsonNode.Parse(await rejected.Content.ReadAsStringAsync())!["title"]!
            .GetValue<string>()
            .ShouldBe("Có quá nhiều yêu cầu.");

        await using var refreshFactory = new ProblemDetailsWebApiFactory();
        using var refreshClient = RequestLocalizationTests.CreateClient(refreshFactory);
        refreshClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi");
        using var refresh = await refreshClient.PostAsJsonAsync(
            "/api/v1/users/refresh",
            new { refreshToken = "invalid-synthetic-token" }
        );
        refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refresh.Headers.WwwAuthenticate.ShouldNotBeEmpty();
        refresh.Content.Headers.ContentLanguage.ShouldBe(["vi"]);
    }

    [Test]
    public async Task BindingAndSerializationShouldRemainInvariantAndLossless()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        foreach (var language in new[] { "en", "vi" })
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                "/__tests/localization/binding"
            );
            request.Headers.AcceptLanguage.ParseAdd(language);
            request.Content = new StringContent(
                """
                {"code":"R","typeLabel":"Phòng của tôi","currentRentalAmount":9223372036854775807,"capacity":1,"status":"available","area":99999999.99}
                """,
                Encoding.UTF8,
                "application/json"
            );
            using var response = await client.SendAsync(request);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            body["currentRentalAmount"]!.GetValue<long>().ShouldBe(long.MaxValue);
            body["area"]!.GetValue<decimal>().ShouldBe(99999999.99m);
            body["typeLabel"]!.GetValue<string>().ShouldBe("Phòng của tôi");

            using var invalidRequest = new HttpRequestMessage(
                HttpMethod.Post,
                "/__tests/localization/binding"
            );
            invalidRequest.Headers.AcceptLanguage.ParseAdd(language);
            invalidRequest.Content = new StringContent(
                """
                {"code":"R","typeLabel":"Studio","currentRentalAmount":0,"capacity":1,"status":"available","area":"1,5"}
                """,
                Encoding.UTF8,
                "application/json"
            );
            using var invalid = await client.SendAsync(invalidRequest);
            invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    [Test]
    public async Task RegisteredPasswordValidatorShouldUseLocalizedDescriberAndExistingPolicy()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = RequestLocalizationTests.CreateClient(factory);
        using var scope = factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        manager.Options.Password.RequiredLength.ShouldBe(6);
        manager.Options.Password.RequireDigit.ShouldBeTrue();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("vi");
            var validator = scope
                .ServiceProvider.GetServices<IPasswordValidator<ApplicationUser>>()
                .Single();
            var result = await validator.ValidateAsync(manager, new ApplicationUser(), "aa");
            result.Succeeded.ShouldBeFalse();
            result
                .Errors.Single(error => error.Code == "PasswordTooShort")
                .Description.ShouldBe("Mật khẩu phải có ít nhất 6 ký tự.");
            result
                .Errors.Single(error => error.Code == "PasswordRequiresDigit")
                .Description.ShouldBe("Mật khẩu phải có ít nhất một chữ số ('0'-'9').");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
