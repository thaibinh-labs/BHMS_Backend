using Ardalis.GuardClauses;
using BHMS_Backend.Application.Common.Exceptions;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace BHMS_Backend.Web.FunctionalTests;

/// <summary>
/// Adds test-only endpoints after the production pipeline has been configured so contract tests
/// can exercise each exception path through the real exception middleware.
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
                endpoints.MapGet("/__tests/errors/validation", static () => Throw(
                    new ValidationException(
                    [
                        new ValidationFailure("roomId", "Room ID is required."),
                        new ValidationFailure("roomId", "Room ID must be valid."),
                    ])));
                endpoints.MapGet("/__tests/errors/forbidden", static () => Throw(
                    new ForbiddenAccessException()));
                endpoints.MapGet("/__tests/errors/not-found", static () => Throw(
                    new NotFoundException("Room", "hidden")));
                endpoints.MapGet("/__tests/errors/duplicate", static () => Throw(
                    new ConflictException(
                        ConflictKind.Duplicate,
                        "A resource with the same business key already exists.")));
                endpoints.MapGet("/__tests/errors/lifecycle", static () => Throw(
                    new ConflictException(
                        ConflictKind.Lifecycle,
                        "The requested lifecycle transition is not allowed.")));
                endpoints.MapGet("/__tests/errors/concurrency", static () => Throw(
                    new ConflictException(
                        ConflictKind.Concurrency,
                        "The resource changed after it was loaded.",
                        currentVersion: "17")));
                endpoints.MapGet("/__tests/errors/unexpected", static () => Throw(
                    new InvalidOperationException(
                        "Npgsql provider failed with password=do-not-leak and an internal stack trace.")));
            });
        };
    }

    private static IResult Throw(Exception exception) => throw exception;
}
