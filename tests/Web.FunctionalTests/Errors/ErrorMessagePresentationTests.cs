using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Infrastructure.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace BHMS_Backend.Web.FunctionalTests.Errors;

public sealed class ErrorMessagePresentationTests
{
    [TestCase(400, "One or more validation errors occurred.", "validation_failed", "15.5.1")]
    [TestCase(401, "Authentication is required.", "authentication_required", "15.5.2")]
    [TestCase(403, "Access to this resource is forbidden.", "forbidden", "15.5.4")]
    [TestCase(404, "The specified resource was not found.", "resource_not_found", "15.5.5")]
    [TestCase(
        409,
        "The request conflicts with the current resource state.",
        "http_error",
        "15.5.10"
    )]
    [TestCase(500, "An unexpected error occurred.", "unexpected_error", "15.6.1")]
    [TestCase(429, "Too many requests.", "http_error", null)]
    public void MissingTitlesShouldUseTheExistingResourceOrFrameworkFallback(
        int status,
        string title,
        string code,
        string? section
    )
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "en" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var http = new DefaultHttpContext();
                http.Response.StatusCode = status;
                var problem = new ProblemDetails();
                ApiProblemDetailsDefaults.Customize(
                    new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem }
                );
                problem.Status.ShouldBe(status);
                problem.Title.ShouldBe(title);
                problem.Type.ShouldBe(
                    section is null
                        ? "about:blank"
                        : $"https://tools.ietf.org/html/rfc9110#section-{section}"
                );
                problem.Extensions["code"].ShouldBe(code);
                problem
                    .Extensions["traceId"]
                    .ShouldBeOfType<string>()
                    .ShouldNotBeNullOrWhiteSpace();
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Test]
    public void CustomizationShouldPreserveExistingStatusTitleTypeDetailAndCode()
    {
        var http = new DefaultHttpContext();
        http.Response.StatusCode = 500;
        var problem = new ProblemDetails
        {
            Status = 409,
            Title = "Explicit title",
            Type = "urn:explicit:problem",
            Detail = "Explicit safe detail.",
        };
        problem.Extensions["code"] = "explicit_code";

        ApiProblemDetailsDefaults.Customize(
            new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem }
        );

        problem.Status.ShouldBe(409);
        problem.Title.ShouldBe("Explicit title");
        problem.Type.ShouldBe("urn:explicit:problem");
        problem.Detail.ShouldBe("Explicit safe detail.");
        problem.Extensions["code"].ShouldBe("explicit_code");
    }

    [TestCase("en")]
    [TestCase("vi-VN")]
    public async Task RejectedLoginShouldRetainItsExplicitSafeTitleAndDetail(string culture)
    {
        await using var rootFactory = new ProblemDetailsWebApiFactory();
        await using var factory = rootFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<SignInManager<ApplicationUser>, RejectingSignInManager>()
            )
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(culture);
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            using var response = await client.PostAsJsonAsync(
                "/api/v1/users/login",
                new
                {
                    email = "resource-check@example.test",
                    password = "input-that-must-not-be-echoed",
                }
            );
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
            var body = await response.Content.ReadAsStringAsync();
            var problem = JsonNode.Parse(body)!.AsObject();
            problem["title"]!
                .GetValue<string>()
                .ShouldBe(culture == "en" ? "Authentication failed" : "Đăng nhập không thành công");
            problem["detail"]!
                .GetValue<string>()
                .ShouldBe(
                    culture == "en"
                        ? "The login credentials are invalid."
                        : "Thông tin đăng nhập không hợp lệ."
                );
            problem["code"]!.GetValue<string>().ShouldBe("authentication_required");
            problem["traceId"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
            body.ShouldNotContain("input-that-must-not-be-echoed");
            body.ShouldNotContain("resource-check@example.test");
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    private sealed class RejectingSignInManager : SignInManager<ApplicationUser>
    {
        public RejectingSignInManager(
            UserManager<ApplicationUser> users,
            IHttpContextAccessor context,
            IUserClaimsPrincipalFactory<ApplicationUser> claims,
            IOptions<IdentityOptions> options,
            ILogger<SignInManager<ApplicationUser>> logger,
            IAuthenticationSchemeProvider schemes,
            IUserConfirmation<ApplicationUser> confirmation
        )
            : base(users, context, claims, options, logger, schemes, confirmation) { }

        public override Task<SignInResult> PasswordSignInAsync(
            string userName,
            string password,
            bool isPersistent,
            bool lockoutOnFailure
        ) => Task.FromResult(SignInResult.Failed);
    }
}
