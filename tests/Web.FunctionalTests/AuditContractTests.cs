using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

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
        response.IsActorAccessRedacted.ShouldBeTrue();
        response.BusinessReason.ShouldBeNull();
        response.Event.ResourceReference.ShouldBeNull();
        response.Actor.Roles.Single().Name.ShouldBeEmpty();
        response.Actor.Capabilities.ShouldBeEmpty();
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
}
