using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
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
    private const string RoleId = "33333333-3333-4333-8333-333333333333";
    private readonly Guid _reader = Guid.NewGuid();
    private Mock<IAccessService> _access = null!;
    private Mock<IAuditReadStore> _store = null!;
    private AuditIdentityBatch? _batch;

    [SetUp]
    public void SetUp()
    {
        _batch = null;
        _access = new(MockBehavior.Strict);
        _access
            .Setup(value =>
                value.GetPropertyScopeAsync(
                    _reader,
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new PropertyScope(true, new HashSet<Guid>()));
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
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>
                    {
                        [new("Role", Guid.Parse(RoleId), Guid.Parse(PropertyId))] = new(
                            null,
                            "Current role"
                        ),
                    }
                )
            );
    }

    [Test]
    public async Task BothSidesShouldYieldNeutralContextualReferencesWithoutRewritingEvidence()
    {
        var prior = $"{PropertyId}:{RoleId}:billing.manage";
        var after = $"{prior};{OtherPropertyId}:{RoleId}:invoice.manage";
        var original = Detail(
            AuditAction.ReplaceUserAccess,
            new("Assignments", prior, after, false),
            new("IsGlobalOwner", "False", "False", false)
        );
        var result = await Enrich(original);
        result.Count.ShouldBe(4);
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
        result
            .Single(value => value.Type == "Role" && value.PropertyId == Guid.Parse(PropertyId))
            .Current!.Name.ShouldBe("Current role");
        result
            .Single(value =>
                value.Type == "Role" && value.PropertyId == Guid.Parse(OtherPropertyId)
            )
            .Current.ShouldBeNull();
        original.Changes[0].Before.ShouldBe(prior);
        original.Changes[0].After.ShouldBe(after);
        original.Changes[1].After.ShouldBe("False");
        _batch!.PropertyIds.Count.ShouldBe(2);
        _batch.Targets.Count.ShouldBe(2);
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
            new AuditChangeDto(
                "Assignments",
                null,
                $"{PropertyId}:{RoleId}:",
                scenario == "Redacted"
            )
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
        _access.VerifyNoOtherCalls();
    }

    [TestCase("not-an-assignment")]
    [TestCase(PropertyId + ":" + RoleId)]
    [TestCase(PropertyId + ":" + RoleId + ":audit.read;")]
    [TestCase(PropertyId + ":" + RoleId + ":audit.read;" + PropertyId + ":" + RoleId + ":")]
    [TestCase("00000000-0000-0000-0000-000000000000:" + RoleId + ":")]
    [TestCase(PropertyId + ":" + RoleId + ":audit.read,,invoice.manage")]
    [TestCase(PropertyId + ":" + RoleId + ":audit.read\nspoofed")]
    public async Task MalformedFieldsShouldNotPartiallyDiscloseReferences(string malformed)
    {
        var detail = Detail(
            AuditAction.ReplaceUserAccess,
            new AuditChangeDto("Assignments", $"{PropertyId}:{RoleId}:", malformed, false)
        );
        (await Enrich(detail)).ShouldBeEmpty();
        _store.VerifyNoOtherCalls();
        _access.VerifyNoOtherCalls();
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public async Task DirectoryLabelsShouldRequireCurrentCapabilitiesAtTheRecordedContext(
        bool users,
        bool roles
    )
    {
        Scope(Capabilities.PropertyRead, false);
        Scope(Capabilities.AccessUsersManage, users);
        Scope(Capabilities.AccessRolesManage, roles);
        var detail = Detail(
            AuditAction.ReplacePropertyAccess,
            new AuditChangeDto("RoleId", RoleId, null, false)
        );
        detail = detail with { Event = detail.Event with { PropertyId = Guid.Parse(PropertyId) } };
        var reference = (await Enrich(detail)).Single();
        reference.Id.ShouldBe(Guid.Parse(RoleId));
        reference.Current?.Name.ShouldBe(users || roles ? "Current role" : null);
        if (!users && !roles)
        {
            _store.VerifyNoOtherCalls();
        }
    }

    [Test]
    public async Task DeniedNamesShouldRemainNullEvenWhenTheStoreReturnsUnrequestedIdentities()
    {
        Scope(Capabilities.PropertyRead, true);
        Scope(Capabilities.AccessUsersManage, false);
        Scope(Capabilities.AccessRolesManage, false);
        var result = await Enrich(
            Detail(
                AuditAction.ReplaceUserAccess,
                new AuditChangeDto("Assignments", "", $"{PropertyId}:{RoleId}:", false)
            )
        );
        result.Single(value => value.Type == "Property").Current.ShouldNotBeNull();
        result.Single(value => value.Type == "Role").Current.ShouldBeNull();
        _batch!.Targets.ShouldBeEmpty();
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
        result.Count.ShouldBe(count * 2);
        _store.Verify(
            value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _access.Verify(
            value =>
                value.GetPropertyScopeAsync(
                    _reader,
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Exactly(3)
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
        _access.VerifyNoOtherCalls();
        _store.VerifyNoOtherCalls();
    }

    [Test]
    public async Task RepeatedStaffIdsShouldOnlyResolveOnceAndKeepNullCurrentWhenUnavailable()
    {
        var result = await Enrich(
            Detail(
                AuditAction.ResetDevelopmentAccess,
                new AuditChangeDto("DeactivatedStaffIds", null, $"{RoleId},{RoleId}", false)
            )
        );
        result.Single().ShouldBe(new AuditReferenceDto("User", Guid.Parse(RoleId), null, null));
        _batch!.Targets.Single().ShouldBe(new AuditIdentityKey("User", Guid.Parse(RoleId), null));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ReaderRevisionShouldBeRecheckedAfterReferenceLookup(bool revoke)
    {
        var version = Guid.NewGuid();
        var read = false;
        var detail = Detail(
            AuditAction.ReplaceUserAccess,
            new AuditChangeDto("Assignments", "", $"{PropertyId}:{RoleId}:", false)
        );
        _access
            .Setup(value => value.GetAccessVersionAsync(_reader, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => revoke && read ? Guid.NewGuid() : version);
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
                    [new("Assignments", "", $"{PropertyId}:{RoleId}:")],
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
        var user = new Mock<IUser>();
        user.SetupGet(value => value.Id).Returns(_reader);
        var catalog = new AuditContractCatalog(
            [new UserAuditDefinitions(), new AccessAuditDefinitions()],
            AccessAuditDefinitions.RoleRead
        );
        var result = await new GetAuditDetailQueryHandler(
            _store.Object,
            new AuditReadAccess(_access.Object, user.Object),
            _access.Object,
            new AuditReadProjector(catalog),
            new AuditIdentityEnricher(_store.Object, _access.Object, catalog),
            new AccessAuditReferenceEnricher(_store.Object, _access.Object)
        ).Handle(new(detail.Event.Id), CancellationToken.None);
        read.ShouldBeTrue();
        if (revoke)
        {
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        }
        else
        {
            result.Value.Changes.ShouldBe(detail.Changes);
            result.Value.References.Count.ShouldBe(2);
        }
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
            new AuditChangeDto("Assignments", null, $"{PropertyId}:{RoleId}:", false)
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
    public async Task OutOfScopeHistoryShouldNotReachDirectoryLookups()
    {
        var detail = Detail(
            AuditAction.ReplacePropertyAccess,
            new AuditChangeDto("RoleId", null, RoleId, false)
        );
        detail = detail with { Event = detail.Event with { PropertyId = Guid.Parse(PropertyId) } };
        var result = await new AccessAuditReferenceEnricher(
            _store.Object,
            _access.Object
        ).EnrichAsync(
            detail,
            new(
                _reader,
                Guid.NewGuid(),
                new(false, new HashSet<Guid> { Guid.Parse(OtherPropertyId) })
            ),
            CancellationToken.None
        );
        result.ShouldBeEmpty();
        _access.VerifyNoOtherCalls();
        _store.VerifyNoOtherCalls();
    }

    private Task<IReadOnlyList<AuditReferenceDto>> Enrich(AuditDetailDto detail) =>
        new AccessAuditReferenceEnricher(_store.Object, _access.Object).EnrichAsync(
            detail,
            new(_reader, Guid.NewGuid(), new(true, new HashSet<Guid>())),
            CancellationToken.None
        );

    private void Scope(string capability, bool allowed) =>
        _access
            .Setup(value =>
                value.GetPropertyScopeAsync(_reader, capability, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new PropertyScope(
                    false,
                    allowed ? new HashSet<Guid> { Guid.Parse(PropertyId) } : new HashSet<Guid>()
                )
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
