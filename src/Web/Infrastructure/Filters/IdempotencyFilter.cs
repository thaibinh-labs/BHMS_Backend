using System.Text;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Idempotency;
using BHMS_Backend.Web.Infrastructure.Messages;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.Infrastructure.Filters;

/// <summary>
/// Create idempotency: an Idempotency-Key makes a create commit at most once
/// and replays its original response for
/// <see cref="IdempotencyStore.ReceiptLifetime"/>.
/// </summary>
internal sealed class IdempotencyFilter(string capability, bool propertyScoped, bool required)
    : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";

    /// <summary>How long a completed create may wait for its receipt before replay gives up.</summary>
    private static readonly TimeSpan s_receiptGracePeriod = TimeSpan.FromMinutes(1);

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var http = context.HttpContext;
        var header = http.Request.Headers[HeaderName];
        var services = http.RequestServices;
        if (header.Count == 0 && required)
        {
            return ApplicationErrors
                .Validation(HeaderName, HttpErrorMessages.IdempotencyKeyRequired)
                .ToHttpResult();
        }
        if (header.Count == 0 || services.GetRequiredService<IUser>().Id is not { } actorId)
        {
            return await next(context);
        }
        if (header.Count != 1 || !IsValidKey(header[0]))
        {
            return ApplicationErrors
                .Validation(HeaderName, HttpErrorMessages.IdempotencyKeyInvalid)
                .ToHttpResult();
        }

        var store = services.GetRequiredService<IdempotencyStore>();
        var cancellationToken = http.RequestAborted;
        var keyDigest = IdempotencyStore.KeyDigest(header[0]!);
        var intentDigest = store.IntentDigest(CanonicalIntent(context));
        var record =
            await store.FindAsync(actorId, keyDigest, cancellationToken)
            ?? await store.RegisterAsync(actorId, keyDigest, intentDigest, cancellationToken);

        if (record.DigestKeyId != store.DigestKeyId)
        {
            // The intent cannot be verified, so it must never be treated as new.
            return Expired();
        }
        if (!record.IntentDigest.AsSpan().SequenceEqual(intentDigest))
        {
            return ApplicationErrors
                .Concurrency(HttpErrorMessages.IdempotencyKeyReused)
                .ToHttpResult();
        }
        if (record.CompletedAt is not null)
        {
            return await ReplayAsync(http, record, actorId, cancellationToken);
        }

        store.Arm(record.Id);
        object? result;
        try
        {
            result = await next(context);
        }
        catch (IdempotencyCompletedException)
        {
            var completed = await store.FindAsync(actorId, keyDigest, cancellationToken);
            return await ReplayAsync(http, completed!, actorId, cancellationToken);
        }

        var committed = await store.FindAsync(actorId, keyDigest, cancellationToken);
        if (
            committed?.CompletedAt is not null
            && result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 and var status }
            && result is IValueHttpResult { Value: var value }
        )
        {
            var serializerOptions = services
                .GetRequiredService<IOptions<JsonOptions>>()
                .Value.SerializerOptions;
            var body = JsonSerializer.Serialize(value, serializerOptions);
            var location = result.GetType().GetProperty("Location")?.GetValue(result) as string;
            // The business data is committed: a client disconnect must not abort the receipt.
            await store.SaveReceiptAsync(committed, status, location, body, CancellationToken.None);
        }
        return result;
    }

    private async Task<IResult> ReplayAsync(
        HttpContext http,
        IdempotencyRecord record,
        Guid actorId,
        CancellationToken cancellationToken
    )
    {
        var access = http.RequestServices.GetRequiredService<IAccessService>();
        if (propertyScoped)
        {
            var propertyId = Guid.Parse((string)http.Request.RouteValues["propertyId"]!);
            var propertyAccess = await access.GetPropertyAccessAsync(
                actorId,
                propertyId,
                cancellationToken
            );
            if (propertyAccess.IsFailure)
            {
                return propertyAccess.Error.ToHttpResult();
            }
            if (!propertyAccess.Value.EffectiveCapabilities.Contains(capability))
            {
                return ApplicationErrors.Forbidden().ToHttpResult();
            }
        }
        else if (!await access.HasCapabilityAsync(actorId, capability, cancellationToken))
        {
            return ApplicationErrors.Forbidden().ToHttpResult();
        }

        var now = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        if (record.ResponseBody is null || record.ResponseStatus is not { } status)
        {
            // Completed without a receipt: the first request is still finishing, unless it never
            // will (the process stopped between commit and receipt). After the grace period the
            // create is known to exist but can't be replayed, so the client reloads instead of
            // retrying forever.
            return
                record.ReceiptExpiresAt is null && record.CompletedAt + s_receiptGracePeriod > now
                ? ApplicationErrors.Concurrency().ToHttpResult()
                : Expired();
        }
        if (record.ReceiptExpiresAt <= now)
        {
            return Expired();
        }

        if (record.ResponseLocation is { } location)
        {
            http.Response.Headers.Location = location;
        }
        return Results.Text(record.ResponseBody, "application/json", Encoding.UTF8, status);
    }

    private static IResult Expired() =>
        ApplicationErrors.Lifecycle(HttpErrorMessages.IdempotencyReceiptExpired).ToHttpResult();

    internal static bool IsValidKey(string? key) =>
        key is { Length: > 0 and <= 128 } && key.All(character => character is >= '!' and <= '~');

    internal static string CanonicalIntent(EndpointFilterInvocationContext context)
    {
        var http = context.HttpContext;
        var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var routeValues = string.Join(
            '&',
            http.Request.RouteValues.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}")
        );
        var body = BodyArgument(context);
        var bodyJson = body is null ? string.Empty : JsonSerializer.Serialize(body, body.GetType());
        return $"v{IdempotencyStore.IntentVersion}\n{http.Request.Method}\n{route}\n{routeValues}\n{bodyJson}";
    }

    /// <summary>The handler argument bound from the request body, or null when it has none.</summary>
    private static object? BodyArgument(EndpointFilterInvocationContext context)
    {
        // The same metadata OpenAPI reads, so a body bound with or without [FromBody] is found.
        var bodyType = context
            .HttpContext.GetEndpoint()
            ?.Metadata.GetMetadata<IAcceptsMetadata>()
            ?.RequestType;
        return bodyType is null
            ? null
            : context.Arguments.FirstOrDefault(argument => bodyType.IsInstanceOfType(argument));
    }
}

internal static class IdempotencyEndpointExtensions
{
    /// <summary>Accepts an Idempotency-Key, optional unless required; replay rechecks the given capability.</summary>
    public static RouteHandlerBuilder WithIdempotency(
        this RouteHandlerBuilder builder,
        string capability,
        bool propertyScoped,
        bool required = false
    ) =>
        builder
            .AddEndpointFilter(new IdempotencyFilter(capability, propertyScoped, required))
            .ProducesProblem(StatusCodes.Status409Conflict);
}
