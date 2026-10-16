using BHMS_Backend.Application.Audit;
using ValidationException = BHMS_Backend.Application.Common.Exceptions.ValidationException;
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
            DateTimeOffset.UtcNow);
        var token = codec.Protect(state);
        token.ShouldNotContain("property.update");
        codec.Unprotect(token).ShouldBe(state);
        Should.Throw<ValidationException>(() => codec.Unprotect(token[..^4] + "AAAA"));
        Should.Throw<ValidationException>(() => new AuditCursorCodec(new EphemeralDataProtectionProvider()).Unprotect(token));
    }

    [TestCase("")]
    [TestCase("invalid")]
    public void InvalidCursorShouldBeAFieldValidationFailure(string token)
    {
        var exception = Should.Throw<ValidationException>(() =>
            new AuditCursorCodec(new EphemeralDataProtectionProvider()).Unprotect(token));
        exception.Errors.Keys.ShouldContain("cursor");
    }
}
