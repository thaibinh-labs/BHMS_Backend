using System.Globalization;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.FunctionalTests.Errors;
using BHMS_Backend.Web.FunctionalTests.Hosting;
using BHMS_Backend.Web.Infrastructure.Errors;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Web.FunctionalTests.Support;

/// <summary>
/// Adds test-only endpoints after the production pipeline has been configured so contract tests
/// can exercise result contracts and unexpected faults through the production HTTP pipeline.
/// </summary>
internal sealed class ProblemDetailsContractStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            next(app);

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet(
                    "/__tests/localization/culture",
                    async (HttpContext context, LocalizationProbeState probe) =>
                    {
                        var before = CultureInfo.CurrentUICulture.Name;
                        if (context.Request.Query.ContainsKey("overlap"))
                        {
                            await probe.ArriveAsync(context.RequestAborted);
                        }
                        await Task.Yield();
                        return Results.Ok(
                            new
                            {
                                before,
                                after = CultureInfo.CurrentUICulture.Name,
                                dataCulture = CultureInfo.CurrentCulture.Name,
                                number = 1234.5m.ToString(),
                                message = ApplicationErrors.Concurrency().SafeMessage,
                            }
                        );
                    }
                );
                endpoints.MapPost(
                    "/__tests/localization/validate",
                    (CreatePropertyCommand command, IValidator<CreatePropertyCommand> validator) =>
                    {
                        var validation = validator.Validate(command);
                        return ApplicationErrors
                            .Validation(
                                validation
                                    .Errors.GroupBy(failure => failure.PropertyName)
                                    .ToDictionary(
                                        group => group.Key,
                                        group =>
                                            group.Select(failure => failure.ErrorMessage).ToArray()
                                    )
                            )
                            .ToHttpResult();
                    }
                );
                endpoints.MapPost(
                    "/__tests/localization/binding",
                    (CreateRoomRequest request) => Results.Ok(request)
                );
                endpoints.MapMethods(
                    "/__tests/localization/status/{status:int}",
                    ["GET", "HEAD"],
                    (HttpContext context, int status) =>
                    {
                        context.Response.Headers.Vary = "Origin";
                        context.Response.Headers.CacheControl = "private";
                        context.Response.Headers["X-Synthetic"] = "preserved";
                        return Results.StatusCode(status);
                    }
                );
                endpoints
                    .MapGet("/__tests/localization/limited", () => Results.Ok())
                    .RequireRateLimiting(RateLimitPolicies.Login);
                endpoints
                    .MapGet("/__tests/localization/refresh-limited", () => Results.Ok())
                    .RequireRateLimiting(RateLimitPolicies.Refresh);
                endpoints
                    .MapGet("/__tests/localization/user-limited", () => Results.Ok())
                    .RequireRateLimiting(RateLimitPolicies.CredentialChange);
                endpoints
                    .MapGet("/__tests/localization/protected", () => Results.Ok())
                    .RequireAuthorization();
                endpoints.MapGet(
                    "/__tests/localization/forbid",
                    async (HttpContext context, IAuthorizationMiddlewareResultHandler handler) =>
                    {
                        await handler.HandleAsync(
                            _ => Task.CompletedTask,
                            context,
                            new AuthorizationPolicyBuilder(IdentityConstants.BearerScheme)
                                .RequireAuthenticatedUser()
                                .Build(),
                            PolicyAuthorizationResult.Forbid()
                        );
                    }
                );
                endpoints.MapGet(
                    "/__tests/localization/existing",
                    async (HttpContext context) =>
                    {
                        context.Response.StatusCode = 400;
                        await context.Response.WriteAsync("existing response");
                    }
                );
                foreach (
                    var path in new[]
                    {
                        "validation",
                        "forbidden",
                        "not-found",
                        "duplicate",
                        "lifecycle",
                        "concurrency",
                    }
                )
                {
                    var errorPath = path;
                    endpoints.MapGet(
                        $"/__tests/errors/{path}",
                        () => ResultProblemDetailsTests.CreateError(errorPath).ToHttpResult()
                    );
                }
                endpoints.MapGet(
                    "/__tests/errors/unauthenticated",
                    static () => Throw(new AuthenticationRequiredException())
                );
                endpoints.MapGet(
                    "/__tests/errors/foreign-unauthorized",
                    static () => Throw(new UnauthorizedAccessException("file access denied"))
                );
                endpoints.MapGet(
                    "/__tests/errors/payload-too-large",
                    static () =>
                        Throw(
                            new BadHttpRequestException(
                                "Request body too large.",
                                StatusCodes.Status413PayloadTooLarge
                            )
                        )
                );
                endpoints.MapGet(
                    "/__tests/results/{path}",
                    static (string path) =>
                        ResultProblemDetailsTests.CreateError(path).ToHttpResult()
                );
                endpoints.MapGet(
                    "/__tests/errors/unexpected",
                    static () =>
                        Throw(
                            new InvalidOperationException(
                                "Npgsql provider failed with password=do-not-leak and an internal stack trace."
                            )
                        )
                );
                endpoints.MapGet("/__tests/observability/failure", SendSensitiveRequest);
                endpoints.MapGet(
                    "/__tests/errors/binding",
                    static () =>
                        Throw(
                            new BadHttpRequestException(
                                "Submitted secret must not leak.",
                                StatusCodes.Status400BadRequest
                            )
                        )
                );
            });
        };
    }

    private static IResult Throw(Exception exception) => throw exception;

    private static async Task<IResult> SendSensitiveRequest(ISender sender)
    {
        await sender.Send(
            new SensitiveObservabilityRequest(
                Password: "Fake-Password-123!",
                Token: "fake-access-token-value",
                IdentityDocumentNumber: "079999999999",
                Address: "123 Sensitive Street",
                Proof: "data:image/png;base64,full-payment-proof",
                Attachment: "identity-document-front.png",
                WorkflowId: "workflow-2026-0001"
            )
        );

        return Results.Ok();
    }
}
