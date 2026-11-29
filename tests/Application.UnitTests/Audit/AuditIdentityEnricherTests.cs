using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Application.Users.Auditing;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditIdentityEnricherTests
{
    private static readonly AuditCatalog s_catalog = new(
        [
            new PropertyAuditDefinitions(),
            new UserAuditDefinitions(),
            new RoomAuditDefinitions(),
            new AccessAuditDefinitions(),
        ],
        AccessAuditDefinitions.ActorRead
    );
    private readonly Guid _property = Guid.NewGuid();
    private readonly Guid _reader = Guid.NewGuid();

    [TestCase("Succeeded", "property.update", "Property", true)]
    [TestCase("Denied", "property.update", "Property", false)]
    [TestCase("Future", "property.update", "Property", false)]
    [TestCase("Succeeded", "unknown", "Property", false)]
    [TestCase("Succeeded", "property.update", "User", false)]
    [TestCase("Succeeded", "identity.user.create", "User", false)]
    public async Task OnlyRecognizedSuccessfulTargetsWithValidContextReachTheStore(
        string outcome,
        string action,
        string type,
        bool eligible
    )
    {
        var store = Store();
        AuditIdentityBatch? captured = null;
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<AuditIdentityBatch, CancellationToken>((batch, _) => captured = batch)
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
            );
        var row = Row(action, type) with
        {
            Outcome = outcome,
            ActorKind = "System",
            ActorId = null,
        };
        var result = await new AuditIdentityEnricher(store.Object, s_catalog).EnrichAsync(
            [row],
            Reader(),
            CancellationToken.None
        );
        captured!.Targets.Count.ShouldBe(eligible ? 1 : 0);
        result.Single().Id.ShouldBe(row.Id);
        result.Single().ResourceReference.ShouldBe("recorded");
        result.Single().CurrentResource.ShouldBeNull();
    }

    [Test]
    public async Task TargetKeysAreDeduplicatedWithoutCrossPropertyReuse()
    {
        var store = Store();
        var target = Guid.NewGuid();
        var other = Guid.NewGuid();
        var p = Row(AuditAction.UpdateRoom, AuditResourceType.Room) with { ResourceId = target };
        var q = p with { Id = Guid.NewGuid(), PropertyId = other };
        var key = new AuditIdentityKey(AuditResourceType.Room, target, _property);
        var otherKey = new AuditIdentityKey(AuditResourceType.Room, target, other);
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<AuditIdentityBatch, CancellationToken>(
                (batch, _) => batch.Targets.ShouldBe([key, otherKey], ignoreOrder: true)
            )
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>
                    {
                        [key] = new(null, "Current target"),
                    }
                )
            );
        var result = await new AuditIdentityEnricher(store.Object, s_catalog).EnrichAsync(
            [p, p, q],
            Owner(),
            CancellationToken.None
        );
        result[0].CurrentResource!.Name.ShouldBe("Current target");
        result[1].CurrentResource.ShouldBe(result[0].CurrentResource);
        result[2].CurrentResource.ShouldBeNull();
    }

    [Test]
    public async Task AnEligibleEventCannotSupplyAnIdentityToDeniedOrUnknownEventsForTheSameTarget()
    {
        var store = Store();
        var row = Row(AuditAction.UpdateProperty, AuditResourceType.Property);
        var key = new AuditIdentityKey(row.ResourceType, row.ResourceId!.Value, row.PropertyId);
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>
                    {
                        [key] = new("P", "Current property"),
                    }
                )
            );
        var result = await new AuditIdentityEnricher(store.Object, s_catalog).EnrichAsync(
            [
                row,
                row with
                {
                    Id = Guid.NewGuid(),
                    Outcome = "Denied",
                },
                row with
                {
                    Id = Guid.NewGuid(),
                    Action = "historical.unknown",
                },
            ],
            Reader(),
            CancellationToken.None
        );
        result[0].CurrentResource.ShouldNotBeNull();
        result[1].CurrentResource.ShouldBeNull();
        result[2].CurrentResource.ShouldBeNull();
    }

    [Test]
    public async Task EventsOutsideTheScopeAndEmptyPagesDoNotQueryIdentities()
    {
        var store = Store();
        var enricher = new AuditIdentityEnricher(store.Object, s_catalog);
        (await enricher.EnrichAsync([], Reader(), CancellationToken.None)).ShouldBeEmpty();
        var rows = await enricher.EnrichAsync(
            [Row(AuditAction.UpdateProperty, AuditResourceType.Property)],
            new(_reader, new(false, new HashSet<Guid> { Guid.NewGuid() })),
            CancellationToken.None
        );
        rows.Single().CurrentProperty.ShouldBeNull();
        rows.Single().CurrentResource.ShouldBeNull();
        store.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LookupFaultsAndCancellationAreNotDisguisedAsMissingLabels(bool cancel)
    {
        var store = Store();
        Exception failure = cancel
            ? new OperationCanceledException()
            : new InvalidOperationException("Synthetic lookup fault");
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(failure);
        var enricher = new AuditIdentityEnricher(store.Object, s_catalog);
        var error = await Should.ThrowAsync<Exception>(() =>
            enricher.EnrichAsync(
                [Row(AuditAction.UpdateProperty, AuditResourceType.Property)],
                Reader(),
                CancellationToken.None
            )
        );
        if (cancel)
        {
            error.ShouldBeAssignableTo<OperationCanceledException>();
        }
        else
        {
            error.ShouldBeSameAs(failure);
        }
    }

    [Test]
    public async Task ListExcludesLookaheadFromTheIdentityRead()
    {
        var identityRead = false;
        var store = Store();
        var row = Row(AuditAction.UpdateProperty, AuditResourceType.Property);
        var lookahead = row with
        {
            Id = Guid.NewGuid(),
            PropertyId = Guid.NewGuid(),
            ResourceId = Guid.NewGuid(),
        };
        store
            .Setup(value =>
                value.ReadEventsAsync(
                    It.IsAny<PropertyScope>(),
                    It.IsAny<AuditFilters>(),
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new[] { row, lookahead });
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<AuditIdentityBatch, CancellationToken>(
                (batch, _) =>
                {
                    batch.PropertyIds.ShouldBe([_property]);
                    batch.Targets.ShouldBe([
                        new AuditIdentityKey(AuditResourceType.Property, _property, _property),
                    ]);
                    identityRead = true;
                }
            )
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
            );
        var current = new CurrentAccess();
        current.SetUser(_reader);
        current.SetScope(new(true, new HashSet<Guid>()));
        var codec = new Mock<IAuditCursorCodec>();
        codec.Setup(value => value.Protect(It.IsAny<AuditCursor>())).Returns("opaque");
        var readAccess = new AuditReadAccess(current, Mock.Of<IAccessReader>());
        var search = new AuditSearchNormalizer(TimeProvider.System, codec.Object);
        var result = await new GetAuditEventsQueryHandler(
            store.Object,
            readAccess,
            search,
            new AuditReadProjector(s_catalog),
            new AuditIdentityEnricher(store.Object, s_catalog)
        ).Handle(new(Limit: 1), CancellationToken.None);
        identityRead.ShouldBeTrue();
        result.Value.Items.Select(value => value.Id).ShouldBe([row.Id]);
        result.Value.HasMore.ShouldBeTrue();
        result.Value.NextCursor.ShouldBe("opaque");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task UserNamesAreShownOnlyToTheOwner(bool owner)
    {
        var store = Store();
        store
            .Setup(value =>
                value.ReadCurrentIdentitiesAsync(
                    It.IsAny<AuditIdentityBatch>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<AuditIdentityBatch, CancellationToken>(
                (batch, _) => batch.Targets.Count.ShouldBe(owner ? 1 : 0)
            )
            .ReturnsAsync(
                new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
            );
        var row = Row(AuditAction.SetUserStatus, AuditResourceType.User) with { PropertyId = null };
        await new AuditIdentityEnricher(store.Object, s_catalog).EnrichAsync(
            [row],
            owner ? Owner() : Reader(),
            CancellationToken.None
        );
        if (!owner)
        {
            // A staff reader resolves no name for a global event, so nothing is looked up.
            store.VerifyNoOtherCalls();
        }
    }

    private AuditSummaryDto Row(string action, string type) =>
        new(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "User",
            Guid.NewGuid(),
            action,
            type,
            _property,
            _property,
            "recorded",
            "Succeeded",
            null,
            null
        );

    private AuditReaderSession Reader() =>
        new(_reader, new(false, new HashSet<Guid> { _property }));

    private AuditReaderSession Owner() => new(_reader, new(true, new HashSet<Guid>()));

    private static Mock<IAuditReadStore> Store() => new(MockBehavior.Strict);
}
