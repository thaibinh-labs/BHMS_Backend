using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.AspNetCore.DataProtection;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Auditing;

public sealed class AuditCursorTests
{
    [Test]
    public void ExistingV1PayloadShouldRemainReadableWithTheSameProtectionPurpose()
    {
        // Literal pre-refactor payload: do not derive expected member names from production types.
        const string payload = """
            {"Version":1,"Purpose":"events","ReaderId":"11111111-1111-1111-1111-111111111111","AccessVersion":"22222222-2222-2222-2222-222222222222","Filters":{"PropertyId":"33333333-3333-3333-3333-333333333333","ActorId":null,"ActorKind":null,"Action":"property.update","ResourceType":null,"ResourceId":null,"Outcome":null,"ReasonCode":null,"WorkflowReference":null,"FromUtc":"2026-10-19T12:34:56.123456+00:00","ToUtc":"2026-10-26T12:34:56.123456+00:00","Limit":50,"Search":null},"LastId":"44444444-4444-4444-4444-444444444444","LastOccurredAtUtc":"2026-10-25T12:34:56.123456+00:00","LastDisplayName":null}
            """;
        var provider = new EphemeralDataProtectionProvider();
        var protector = provider.CreateProtector("BHMS.AuditRead.Cursor.v1");
        var codec = new AuditCursorCodec(provider);

        var cursor = codec.Unprotect(protector.Protect(payload)).Value;

        cursor.Version.ShouldBe(1);
        cursor.Purpose.ShouldBe("events");
        cursor.ReaderId.ShouldBe(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        cursor.AccessVersion.ShouldBe(Guid.Parse("22222222-2222-2222-2222-222222222222"));
        cursor.Filters.PropertyId.ShouldBe(Guid.Parse("33333333-3333-3333-3333-333333333333"));
        cursor.LastId.ShouldBe(Guid.Parse("44444444-4444-4444-4444-444444444444"));
        cursor.LastOccurredAtUtc.ShouldBe(DateTimeOffset.Parse("2026-10-25T12:34:56.123456+00:00"));
        protector.Unprotect(codec.Protect(cursor)).ShouldBe(payload);
    }

    [Test]
    public void ProtectedCursorShouldRoundTripWithoutExposingFilters()
    {
        var codec = new AuditCursorCodec(new EphemeralDataProtectionProvider());
        var state = new AuditCursor(
            1,
            "events",
            Guid.NewGuid(),
            Guid.NewGuid(),
            new(Action: "property.update", ToUtc: DateTimeOffset.UtcNow, Limit: 50),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow
        );
        var token = codec.Protect(state);
        token.ShouldNotContain("property.update");
        codec.Unprotect(token).Value.ShouldBe(state);
        codec.Unprotect(token[..^4] + "AAAA").Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        new AuditCursorCodec(new EphemeralDataProtectionProvider())
            .Unprotect(token)
            .Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
    }

    [TestCase("")]
    [TestCase("invalid")]
    public void InvalidCursorShouldBeAFieldValidationFailure(string token)
    {
        var result = new AuditCursorCodec(new EphemeralDataProtectionProvider()).Unprotect(token);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldContain("cursor");
    }
}
