using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AccessAuditReferenceEnricherTests
{
    private const string PropertyId = "11111111-1111-4111-8111-111111111111";
    private const string OtherPropertyId = "22222222-2222-4222-8222-222222222222";
    private const string Role = "Manager";
    private readonly Guid _reader = Guid.NewGuid();
    private Mock<IAuditReadStore> _store = null!;
    private AuditIdentityBatch? _batch;

    [SetUp]
    public void SetUp()
    {
        _batch = null;
        _store = new(MockBehavior.Strict);
        _store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<AuditIdentityBatch, CancellationToken>((batch, _) => _batch = batch)
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>
                    {
                        [Guid.Parse(PropertyId)] = new("P1", "Current property"),
                    },
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
            );
    }

    [Test]
    public async Task BothSidesShouldYieldNeutralContextualReferencesWithoutRewritingEvidence()
    {
        var prior = $"{PropertyId}:{Role}:billing.manage";
        var after = $"{prior};{OtherPropertyId}:{Role}:invoice.manage";
        var original = Detail(
            AuditAction.ReplaceUserAccess,
            new("Assignments", prior, after, false),
            new("IsGlobalOwner", "False", "False", false)
        );
        var result = await Enrich(original);
        result.Count.ShouldBe(2);
        result
            .Single(value => value.Type == "Property" && value.Id == Guid.Parse(PropertyId))
            .ShouldBe(
                new AuditReferenceDto(
                    "Property",
                    Guid.Parse(PropertyId),
                    Guid.Parse(PropertyId),
                    new("P1", "Current property")
                )
            );
        original.Changes[0].Before.ShouldBe(prior);
        original.Changes[0].After.ShouldBe(after);
        original.Changes[1].After.ShouldBe("False");
        _batch!.PropertyIds.Count.ShouldBe(2);
        _batch.Targets.ShouldBeEmpty();
        _store.Verify(
            value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [TestCase("Denied")]
    [TestCase("Unknown")]
    [TestCase("Redacted")]
    [TestCase("WrongResource")]
    [TestCase("WrongContext")]
    [TestCase("MissingResource")]
    [TestCase("UnknownField")]
    public async Task HiddenAndIneligibleFieldsShouldNotYieldReferencesOrLookups(string scenario)
    {
        var detail = Detail(
            AuditAction.ReplaceUserAccess,
            new AuditChangeDto("Assignments", null, $"{PropertyId}:{Role}:", scenario == "Redacted")
        );
        detail = scenario switch
        {
            "Denied" => detail with { Event = detail.Event with { Outcome = "Denied" } },
            "Unknown" => detail with { Event = detail.Event with { Action = "future.action" } },
            "WrongResource" => detail with
            {
                Event = detail.Event with { ResourceType = "Property" },
            },
            "WrongContext" => detail with
            {
                Event = detail.Event with { PropertyId = Guid.Parse(PropertyId) },
            },
            "MissingResource" => detail with { Event = detail.Event with { ResourceId = null } },
            "UnknownField" => detail with { Changes = [new("Unknown", null, "private", false)] },
            _ => detail,
        };
        (await Enrich(detail)).ShouldBeEmpty();
        _store.VerifyNoOtherCalls();
    }

    [TestCase("not-an-assignment")]
    [TestCase(PropertyId + ":" + Role)]
    [TestCase(PropertyId + ":" + Role + ":audit.read;")]
    [TestCase(PropertyId + ":" + Role + ":audit.read;" + PropertyId + ":" + Role + ":")]
    [TestCase("00000000-0000-0000-0000-000000000000:" + Role + ":")]
    [TestCase(PropertyId + ":" + Role + ":audit.read,,invoice.manage")]
    [TestCase(PropertyId + ":" + Role + ":audit.read\nspoofed")]
    public async Task MalformedFieldsShouldNotPartiallyDiscloseReferences(string malformed)
    {
        var detail = Detail(
            AuditAction.ReplaceUserAccess,
            new AuditChangeDto("Assignments", $"{PropertyId}:{Role}:", malformed, false)
        );
        (await Enrich(detail)).ShouldBeEmpty();
        _store.VerifyNoOtherCalls();
    }

    [TestCase(1)]
    [TestCase(100)]
    public async Task LookupCountShouldBeIndependentOfAssignmentCount(int count)
    {
        var encoded = string.Join(
            ';',
            Enumerable
                .Range(0, count)
                .Select(_ => $"{Guid.NewGuid():D}:{Guid.NewGuid():D}:future.permission")
        );
        var result = await Enrich(
            Detail(AuditAction.CreateUser, new AuditChangeDto("Assignments", null, encoded, false))
        );
        result.Count.ShouldBe(count);
        _store.Verify(
            value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [TestCase(null)]
    [TestCase("")]
    public async Task AbsentOrEmptyAssignmentsShouldNotNeedReferences(string? value)
    {
        (
            await Enrich(
                Detail(
                    AuditAction.CreateUser,
                    new AuditChangeDto("Assignments", null, value, false)
                )
            )
        ).ShouldBeEmpty();
        _store.VerifyNoOtherCalls();
    }

    [Test]
    public async Task DetailShouldCarryTheReferencesOfItsChanges()
    {
        var read = false;
        var detail = Detail(
            AuditAction.ReplaceUserAccess,
            new AuditChangeDto("Assignments", "", $"{PropertyId}:{Role}:", false)
        );
        _store
            .Setup(value =>
                value.ReadDetailAsync(
                    It.IsAny<PropertyScope>(),
                    detail.Event.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new AuditStoredDetail(
                    detail.Event,
                    null,
                    detail.Actor,
                    [new("Assignments", "", $"{PropertyId}:{Role}:")],
                    null,
                    null
                )
            );
        _store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.Is<AuditIdentityBatch>(batch => batch.PropertyIds.Count == 1),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(() => read = true)
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
            );
        var current = new CurrentAccess();
        current.SetUser(_reader);
        current.SetScope(new(true, new HashSet<Guid>()));
        var catalog = new AuditCatalog(
            [new UserAuditDefinitions(), new AccessAuditDefinitions()],
            AccessAuditDefinitions.ActorRead
        );
        var result = await new GetAuditDetailQueryHandler(
            _store.Object,
            new AuditReadAccess(current, Mock.Of<IAccessReader>()),
            new AuditReadProjector(catalog),
            new AuditIdentityEnricher(_store.Object, catalog),
            new AccessAuditReferenceEnricher(_store.Object)
        ).Handle(new(detail.Event.Id), CancellationToken.None);
        read.ShouldBeTrue();
        result.Value.Changes.ShouldBe(detail.Changes);
        result.Value.References.Count.ShouldBe(1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LookupFailuresAndCancellationShouldNotReturnAnUnverifiedFallback(bool cancel)
    {
        var failure = cancel
            ? (Exception)new OperationCanceledException()
            : new InvalidOperationException("lookup failed");
        _store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(failure);
        var detail = Detail(
            AuditAction.CreateUser,
            new AuditChangeDto("Assignments", null, $"{PropertyId}:{Role}:", false)
        );
        var thrown = await Should.ThrowAsync<Exception>(() => Enrich(detail));
        if (cancel)
        {
            thrown.ShouldBeAssignableTo<OperationCanceledException>();
        }
        else
        {
            thrown.ShouldBeSameAs(failure);
        }
    }

    [Test]
    public async Task GlobalEventsShouldNotReachLookupsForAStaffReader()
    {
        var detail = Detail(
            AuditAction.CreateUser,
            new AuditChangeDto("Assignments", null, $"{PropertyId}:{Role}:", false)
        );
        var result = await Enrich(
            detail,
            new(false, new HashSet<Guid> { Guid.Parse(OtherPropertyId) })
        );
        result.ShouldBeEmpty();
        _store.VerifyNoOtherCalls();
    }

    private Task<IReadOnlyList<AuditReferenceDto>> Enrich(
        AuditDetailDto detail,
        PropertyScope? scope = null
    ) =>
        new AccessAuditReferenceEnricher(_store.Object).EnrichAsync(
            detail,
            new(_reader, scope ?? new(true, new HashSet<Guid>())),
            CancellationToken.None
        );

    private static AuditDetailDto Detail(string action, params AuditChangeDto[] changes) =>
        new(
            new(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                "System",
                null,
                action,
                "User",
                Guid.NewGuid(),
                null,
                null,
                "Succeeded",
                null,
                null
            ),
            null,
            AuditActorSnapshot.System,
            changes,
            null,
            false,
            null,
            false
        );
}
