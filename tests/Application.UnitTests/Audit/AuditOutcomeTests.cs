using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditOutcomeTests
{
    private readonly Guid _reader = Guid.NewGuid();
    private readonly Guid _version = Guid.NewGuid();
    private Mock<IAccessService> _access = null!;
    private Mock<IAuditReadStore> _store = null!;
    private Mock<IAuditCursorCodec> _codec = null!;
    private AuditReadAccess _readAccess = null!;
    private AuditSearchNormalizer _search = null!;

    [SetUp]
    public void SetUp()
    {
        _access = new();
        _store = new(MockBehavior.Strict);
        _codec = new(MockBehavior.Strict);
        _access
            .Setup(value => value.GetAccessVersionAsync(_reader, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_version);
        _access
            .Setup(value =>
                value.GetPropertyScopeAsync(
                    _reader,
                    Capabilities.AuditRead,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new PropertyScope(true, new HashSet<Guid>()));
        var user = new Mock<IUser>();
        user.SetupGet(value => value.Id).Returns(_reader);
        _readAccess = new(_access.Object, user.Object);
        _search = new(TimeProvider.System, _codec.Object);
    }

    [Test]
    public async Task InvalidContinuationShouldReturnFieldFailureBeforeReadingTheStore()
    {
        _codec
            .Setup(value => value.Unprotect("invalid"))
            .Returns(Result<AuditCursor>.Failure(AuditErrors.InvalidCursor()));
        var result = await Handler().Handle(new(Cursor: "invalid"), CancellationToken.None);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["cursor"]);
        result.Error.DenialReasonCode.ShouldBeNull();
        _store.VerifyNoOtherCalls();
    }

    [Test]
    public async Task NoAuditScopeShouldRejectWithoutReadingOrDecoding()
    {
        _access
            .Setup(value =>
                value.GetPropertyScopeAsync(
                    _reader,
                    Capabilities.AuditRead,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new PropertyScope(false, new HashSet<Guid>()));
        var result = await Handler().Handle(new(Cursor: "invalid"), CancellationToken.None);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        result.Error.DenialReasonCode.ShouldBeNull();
        _codec.VerifyNoOtherCalls();
        _store.VerifyNoOtherCalls();
    }

    [Test]
    public async Task RevisionChangeDuringReadShouldWithholdTheMaterializedPage()
    {
        _access
            .SetupSequence(value =>
                value.GetAccessVersionAsync(_reader, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(_version)
            .ReturnsAsync(Guid.NewGuid());
        _store
            .Setup(value =>
                value.ReadEventsAsync(
                    It.IsAny<PropertyScope>(),
                    It.IsAny<AuditFilters>(),
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(Array.Empty<AuditSummaryDto>());
        var result = await Handler().Handle(new(), CancellationToken.None);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        result.Error.DenialReasonCode.ShouldBeNull();
        _codec.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CursorPropertyMustBeAuthorizedBeforeReadingEvenWhenRequestOmitsIt(bool actors)
    {
        var property = Guid.NewGuid();
        _access
            .Setup(value =>
                value.GetPropertyAccessAsync(_reader, property, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PropertyAccess>.Failure(new ApplicationError(ApplicationErrorKind.NotFound))
            );
        _codec
            .Setup(value => value.Unprotect("continuation"))
            .Returns(
                Result<AuditCursor>.Success(
                    new(
                        1,
                        actors ? "actors" : "events",
                        _reader,
                        _version,
                        new(PropertyId: property, ToUtc: DateTimeOffset.UtcNow, Limit: 50),
                        Guid.NewGuid(),
                        DateTimeOffset.UtcNow,
                        actors ? "Actor" : null
                    )
                )
            );
        var error = actors
            ? (
                await new GetAuditActorsQueryHandler(_store.Object, _readAccess, _search).Handle(
                    new(Cursor: "continuation"),
                    CancellationToken.None
                )
            ).Error
            : (await Handler().Handle(new(Cursor: "continuation"), CancellationToken.None)).Error;
        error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        _store.VerifyNoOtherCalls();
    }

    [Test]
    public async Task UnexpectedReadFailuresShouldPropagate()
    {
        var failure = new InvalidOperationException("Read failed.");
        _store
            .Setup(value =>
                value.ReadEventsAsync(
                    It.IsAny<PropertyScope>(),
                    It.IsAny<AuditFilters>(),
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(failure);
        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                Handler().Handle(new(), CancellationToken.None)
            )
        ).ShouldBeSameAs(failure);
    }

    private GetAuditEventsQueryHandler Handler() =>
        new(
            _store.Object,
            _readAccess,
            _search,
            new AuditReadProjector(new AuditContractCatalog([], AuditVisibilityRequirement.Denied)),
            new AuditIdentityEnricher(
                _store.Object,
                _access.Object,
                new AuditContractCatalog([], AuditVisibilityRequirement.Denied)
            )
        );
}
