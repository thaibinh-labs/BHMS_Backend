using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditReadTests
{
    private readonly Guid _reader = Guid.NewGuid();

    private readonly Guid _version = Guid.NewGuid();

    private static readonly DateTimeOffset s_now = DateTimeOffset.Parse(
        "2026-10-12T12:34:56.123456+00:00"
    );

    [Test]
    public void CentralDefaultsShouldBeBoundedAndExactHistoryShouldRemainAvailable()
    {
        var session = Session();
        var central = session.Normalize(new(), null, "events", _reader, _version).Value.Filters;
        central.FromUtc.ShouldBe(s_now.AddDays(-7));
        central.ToUtc.ShouldBe(s_now);
        central.Limit.ShouldBe(50);
        session
            .Normalize(
                new(ResourceType: "User", ResourceId: Guid.NewGuid()),
                null,
                "events",
                _reader,
                _version
            )
            .Value.Filters.FromUtc.ShouldBeNull();
        session
            .Normalize(new(WorkflowReference: "chain"), null, "events", _reader, _version)
            .Value.Filters.FromUtc.ShouldBeNull();
        session
            .Normalize(new(), null, "actors", _reader, _version)
            .Value.Filters.Limit.ShouldBe(20);
    }

    [Test]
    public void QueryValidationShouldRejectPartialDatesAndUnboundedRequests()
    {
        var validator = new GetAuditEventsQueryValidator();
        validator.Validate(new GetAuditEventsQuery(Limit: 101)).IsValid.ShouldBeFalse();
        validator.Validate(new GetAuditEventsQuery(Limit: 0)).IsValid.ShouldBeFalse();
        validator.Validate(new GetAuditEventsQuery(FromUtc: s_now)).IsValid.ShouldBeFalse();
        validator
            .Validate(new GetAuditEventsQuery(FromUtc: s_now, ToUtc: s_now))
            .IsValid.ShouldBeFalse();
        validator
            .Validate(new GetAuditEventsQuery(ResourceId: Guid.NewGuid()))
            .IsValid.ShouldBeFalse();
        validator
            .Validate(new GetAuditEventsQuery(ActorKind: "System", ActorId: Guid.NewGuid()))
            .IsValid.ShouldBeFalse();
        validator.Validate(new GetAuditEventsQuery(PropertyId: Guid.Empty)).IsValid.ShouldBeFalse();
        validator
            .Validate(
                new GetAuditEventsQuery(
                    Action: "historical.unknown",
                    FromUtc: s_now.AddYears(-5),
                    ToUtc: s_now
                )
            )
            .IsValid.ShouldBeTrue();
        new GetAuditActorsQueryValidator()
            .Validate(new GetAuditActorsQuery(Limit: 51))
            .IsValid.ShouldBeFalse();
    }

    [TestCase("reader")]
    [TestCase("version")]
    [TestCase("purpose")]
    [TestCase("filter")]
    [TestCase("limit")]
    public void ContinuationsShouldRejectChangedContext(string mismatch)
    {
        var filters = new AuditFilters(
            Action: "property.update",
            FromUtc: s_now.AddDays(-7),
            ToUtc: s_now,
            Limit: 50
        );
        var cursor = new AuditCursor(
            1,
            "events",
            _reader,
            _version,
            filters,
            Guid.NewGuid(),
            s_now.AddSeconds(-1)
        );
        var codec = new Mock<IAuditCursorCodec>();
        codec.Setup(x => x.Unprotect("token")).Returns(Result<AuditCursor>.Success(cursor));
        var session = Session(codec.Object);
        var input = mismatch switch
        {
            "filter" => new AuditFilters(Action: "property.create"),
            "limit" => new AuditFilters(Limit: 20),
            _ => new AuditFilters(),
        };
        session
            .Normalize(
                input,
                "token",
                mismatch == "purpose" ? "actors" : "events",
                mismatch == "reader" ? Guid.NewGuid() : _reader,
                mismatch == "version" ? Guid.NewGuid() : _version
            )
            .Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
    }

    [Test]
    public void ContinuationsShouldReuseEffectiveDatesAndFullTimestampPrecision()
    {
        var filters = new AuditFilters(FromUtc: s_now.AddDays(-7), ToUtc: s_now, Limit: 50);
        var cursor = new AuditCursor(
            1,
            "events",
            _reader,
            _version,
            filters,
            Guid.NewGuid(),
            s_now.AddTicks(-10)
        );
        var codec = new Mock<IAuditCursorCodec>();
        codec.Setup(x => x.Unprotect("token")).Returns(Result<AuditCursor>.Success(cursor));
        var result = Session(codec.Object)
            .Normalize(new(), "token", "events", _reader, _version)
            .Value;
        result.Filters.ShouldBe(filters);
        result.Cursor!.LastOccurredAtUtc.ShouldBe(s_now.AddTicks(-10));
    }

    [TestCase("version")]
    [TestCase("filters")]
    [TestCase("position")]
    [TestCase("timestamp")]
    public void InvalidProtectedCursorStructureShouldReturnCursorValidation(string invalidPart)
    {
        var cursor = new AuditCursor(
            1,
            "events",
            _reader,
            _version,
            new(ToUtc: s_now, Limit: 50),
            Guid.NewGuid(),
            s_now
        );
        cursor = invalidPart switch
        {
            "version" => cursor with { Version = 2 },
            "filters" => cursor with { Filters = null! },
            "position" => cursor with { LastId = Guid.Empty },
            _ => cursor with { LastOccurredAtUtc = null },
        };
        var codec = new Mock<IAuditCursorCodec>();
        codec.Setup(value => value.Unprotect("token")).Returns(Result<AuditCursor>.Success(cursor));
        var result = Session(codec.Object).Normalize(new(), "token", "events", _reader, _version);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["cursor"]);
        result.Error.DenialReasonCode.ShouldBeNull();
    }

    private static AuditReadSession Session(IAuditCursorCodec? codec = null) =>
        new(
            Mock.Of<IAccessService>(),
            Mock.Of<IUser>(),
            new FixedClock(),
            codec ?? Mock.Of<IAuditCursorCodec>()
        );

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => s_now;
    }
}
