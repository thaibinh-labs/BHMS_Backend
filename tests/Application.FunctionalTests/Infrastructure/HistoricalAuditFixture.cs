using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

// Privileged fixtures model pre-existing history, never a bypass on the production write service.
internal static class HistoricalAuditFixture
{
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<Guid> AppendAsync(ApplicationDbContext context, AuditEventDraft draft)
    {
        var id = Guid.CreateVersion7();
        var roles = JsonSerializer.Serialize(draft.Actor.Roles, s_jsonOptions);
        var capabilities = JsonSerializer.Serialize(draft.Actor.Capabilities, s_jsonOptions);
        var changes = JsonSerializer.Serialize(draft.Changes, s_jsonOptions);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson",
                "Action", "RequiredCapability", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ReasonCode",
                "BusinessReason", "ResourceReference", "ChangesJson", "WorkflowReference")
            VALUES ({id}, {DateTimeOffset.UtcNow}, {draft.Actor.Kind}, {draft.Actor.Id}, {roles}::jsonb, {capabilities}::jsonb,
                {draft.Action}, {draft.RequiredCapability}, {draft.ResourceType}, {draft.ResourceId}, {draft.PropertyId}, 'Succeeded', NULL,
                {draft.BusinessReason}, {draft.ResourceReference}, {changes}::jsonb, {draft.WorkflowReference})
            """
        );

        return id;
    }
}
