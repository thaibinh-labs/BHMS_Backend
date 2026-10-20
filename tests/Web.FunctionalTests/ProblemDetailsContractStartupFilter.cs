using Ardalis.GuardClauses;
using BHMS_Backend.Web.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace BHMS_Backend.Web.FunctionalTests;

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
                    static () => Throw(new UnauthorizedAccessException())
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
