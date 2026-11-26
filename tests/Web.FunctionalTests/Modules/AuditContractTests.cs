using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class AuditContractTests
{
    [Test]
    public async Task ResponseMappingShouldRetainMaskingAndNeverRecoverStoredDetail()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var projector = factory.Services.GetRequiredService<AuditReadProjector>();
        var property = Guid.NewGuid();
        var stored = new AuditStoredDetail(
            new(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                "User",
                Guid.NewGuid(),
                "historical.unknown",
                "Unknown",
                Guid.NewGuid(),
                property,
                "private-reference",
                "Succeeded",
                null,
                null
            ),
            null,
            new(
                "User",
                Guid.NewGuid(),
                [new(Guid.NewGuid(), "private-role")],
                ["private.capability"]
            ),
            [new("Unknown", "private-before", "private-after")],
            "private-reason",
            null
        );
        var masked = projector.Detail(stored, new AuditReaderContext(true, property, [])).Value;
        var response = mapper.Map<AuditDetailResponse>(masked);
        response.IsBusinessReasonRedacted.ShouldBeTrue();
        response.ActorAccessSnapshot.IsRedacted.ShouldBeTrue();
        response.BusinessReason.ShouldBeNull();
        response.Event.Resource.Reference.ShouldBeNull();
        response.ActorAccessSnapshot.Roles.Single().Name.ShouldBeEmpty();
        response.ActorAccessSnapshot.Capabilities.ShouldBeEmpty();
        response.Changes.Single().ShouldBe(new AuditChangeResponse("Unknown", null, null, true));
        var json = JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        json.ShouldNotContain("private-");
        json.ShouldNotContain("changesJson");
        json.ShouldNotContain("isSuccess");
    }

    [Test]
    public async Task CursorPageMappingShouldPreserveNullDatesAndOpaqueContinuation()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var now = DateTimeOffset.UtcNow;
        var response = mapper.Map<AuditPageResponse<AuditSummaryResponse>>(
            new AuditPage<AuditSummaryDto>([], true, "opaque-cursor", null, now)
        );
        response.HasMore.ShouldBeTrue();
        response.NextCursor.ShouldBe("opaque-cursor");
        response.EffectiveFromUtc.ShouldBeNull();
        response.EffectiveToUtc.ShouldBe(now);
        var json = JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        json.ShouldNotContain("totalCount");
        json.ShouldNotContain("pageSize");
    }

    [Test]
    public async Task QueryMappingShouldPreserveFilterValuesForApplicationValidation()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var query = mapper.Map<GetAuditEventsQuery>(
            new SearchAuditEventsRequest(
                PropertyId: Guid.Empty,
                ReasonCode: " historical.code ",
                Limit: 101,
                Cursor: "opaque-token"
            )
        );
        query.PropertyId.ShouldBe(Guid.Empty);
        query.ReasonCode.ShouldBe(" historical.code ");
        query.Cursor.ShouldBe("opaque-token");
        var errors = new GetAuditEventsQueryValidator().Validate(query).Errors;
        errors.Select(error => error.PropertyName).ShouldContain("PropertyId");
        errors.Select(error => error.PropertyName).ShouldContain("Limit");
    }

    [TestCase(null)]
    [TestCase(" Current actor ")]
    public async Task SummaryShouldOrganizeIdentitiesAndPreserveRecordedEvidence(string? name)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var summary = new AuditSummaryDto(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "User",
            Guid.NewGuid(),
            "room.update",
            "Room",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "recorded-code",
            "Succeeded",
            null,
            "workflow",
            name,
            new("AB", "Current property"),
            new("P101", null)
        );
        var response = mapper.Map<AuditSummaryResponse>(summary);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var json = JsonSerializer.SerializeToElement(response, options);
        json.EnumerateObject()
            .Select(field => field.Name)
            .ShouldBe(
                [
                    "id",
                    "occurredAtUtc",
                    "actor",
                    "action",
                    "resource",
                    "property",
                    "outcome",
                    "reasonCode",
                    "workflowReference",
                ],
                ignoreOrder: true
            );
        response.Actor.ShouldBe(new("User", summary.ActorId, name));
        response.Resource.ShouldBe(
            new("Room", summary.ResourceId, "recorded-code", new("P101", null))
        );
        response.Property.ShouldBe(new(summary.PropertyId!.Value, new("AB", "Current property")));
        json.GetProperty("actor").GetProperty("currentDisplayName").GetString().ShouldBe(name);
        var detail = mapper.Map<AuditDetailResponse>(
            new AuditDetailDto(
                summary,
                "property.manage",
                new(
                    "User",
                    summary.ActorId,
                    [new(Guid.NewGuid(), "Recorded role")],
                    ["audit.read"]
                ),
                [],
                null,
                false,
                null,
                true
            )
        );
        var detailJson = JsonSerializer.SerializeToElement(detail, options);
        detailJson.GetProperty("event").GetRawText().ShouldBe(json.GetRawText());
        detailJson.TryGetProperty("actor", out _).ShouldBeFalse();
        detailJson.TryGetProperty("isActorAccessRedacted", out _).ShouldBeFalse();
        detail.ActorAccessSnapshot.IsRedacted.ShouldBeTrue();
        detail.ActorAccessSnapshot.Roles.Single().Name.ShouldBe("Recorded role");
        var global = mapper.Map<AuditSummaryResponse>(
            summary with
            {
                ActorKind = "System",
                ActorId = null,
                ActorDisplayName = null,
                PropertyId = null,
                ResourceId = null,
                CurrentResource = null,
                CurrentProperty = null,
            }
        );
        global.Property.ShouldBeNull();
        global.Actor.Id.ShouldBeNull();
        global.Resource.Id.ShouldBeNull();
        global.Resource.Current.ShouldBeNull();
        mapper
            .Map<AuditSummaryResponse>(summary with { CurrentProperty = null })
            .Property!.Current.ShouldBeNull();
    }

    [Test]
    public async Task OpenApiShouldDescribeNestedIdentitiesAndHistoricalAccessSeparately()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        using var api = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var schemas = api.RootElement.GetProperty("components").GetProperty("schemas");
        var fields = schemas.GetProperty("AuditSummaryResponse").GetProperty("properties");
        fields
            .EnumerateObject()
            .Select(field => field.Name)
            .ShouldBe(
                [
                    "id",
                    "occurredAtUtc",
                    "actor",
                    "action",
                    "resource",
                    "property",
                    "outcome",
                    "reasonCode",
                    "workflowReference",
                ],
                ignoreOrder: true
            );
        schemas
            .GetProperty("AuditEventActorResponse")
            .GetProperty("properties")
            .GetProperty("currentDisplayName")
            .GetProperty("type")
            .EnumerateArray()
            .Select(value => value.GetString())
            .ShouldBe(["string", "null"], ignoreOrder: true);
        var detail = schemas.GetProperty("AuditDetailResponse").GetProperty("properties");
        detail.TryGetProperty("references", out var referenceList).ShouldBeTrue();
        referenceList.GetProperty("type").GetString().ShouldBe("array");
        schemas
            .GetProperty("AuditReferenceResponse")
            .GetProperty("properties")
            .EnumerateObject()
            .Select(value => value.Name)
            .ShouldBe(["type", "id", "propertyId", "current"], ignoreOrder: true);
        schemas
            .GetProperty("AuditChangeResponse")
            .GetProperty("properties")
            .EnumerateObject()
            .Select(value => value.Name)
            .ShouldBe(["name", "before", "after", "isRedacted"], ignoreOrder: true);
        detail.TryGetProperty("actorAccessSnapshot", out _).ShouldBeTrue();
        detail.TryGetProperty("actor", out _).ShouldBeFalse();
        detail.TryGetProperty("isActorAccessRedacted", out _).ShouldBeFalse();
        typeof(AuditFilterOptionsResponse)
            .GetProperties()
            .Select(property => property.Name)
            .ShouldBe(["Actions", "ResourceTypes", "Outcomes", "ActorKinds"], ignoreOrder: true);
    }
}
