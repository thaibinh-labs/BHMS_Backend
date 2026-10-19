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
