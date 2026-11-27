using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shouldly;
// The requests' AuditAction property hides the action constants.
using AuditActions = BHMS_Backend.Application.Common.Auditing.AuditAction;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public class AuthorizationBehaviourTests
{
    private static readonly Guid ActorId = Guid.Parse("019b629d-8a20-7000-8000-000000000042");

    private static readonly Guid ResourceId = Guid.Parse("019b629d-8a20-7000-8000-000000000007");

    private readonly Mock<IUser> _user = new();

    private readonly Mock<IAccessReader> _accessService = new();

    private readonly Mock<IAuditService> _auditService = new();

    private CurrentAccess _currentAccess = new();

    [SetUp]
    public void SetUp()
    {
        _currentAccess = new();
        _user.Reset();
        _accessService.Reset();
        _auditService.Reset();
        _user.SetupGet(user => user.Id).Returns(ActorId);
    }

    [Test]
    public async Task UnmarkedRequestShouldStillRequireASignedInUser()
    {
        _user.SetupGet(user => user.Id).Returns((Guid?)null);
        var nextCalled = false;

        var result = await CreateBehaviour<UnmarkedRequest>()
            .Handle(
                new UnmarkedRequest(),
                _ =>
                {
                    nextCalled = true;
                    return Task.FromResult(Result<string>.Success("handled"));
                },
                CancellationToken.None
            );

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Unauthenticated);
        nextCalled.ShouldBeFalse();
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task RequestsWithoutCapabilitiesShouldRunForASignedInUserWithoutAccessReads()
    {
        var result = await CreateBehaviour<UnmarkedRequest>()
            .Handle(
                new UnmarkedRequest(),
                _ => Task.FromResult(Result<string>.Success("handled")),
                CancellationToken.None
            );

        result.Value.ShouldBe("handled");
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task UnknownCapabilityShouldBeDeniedWithoutConsultingPersistence()
    {
        var nextCalled = false;
        var behaviour = CreateBehaviour<UnknownCapabilityRequest>();

        (
            await behaviour.Handle(
                new UnknownCapabilityRequest(),
                _ =>
                {
                    nextCalled = true;

                    return Task.FromResult(Result<string>.Success("handled"));
                },
                CancellationToken.None
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);

        nextCalled.ShouldBeFalse();
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task MissingCapabilityShouldBeDeniedBeforeHandlerRuns()
    {
        var nextCalled = false;
        _accessService
            .Setup(service =>
                service.HasCapabilityAsync(
                    ActorId,
                    Capabilities.PropertyRead,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        (
            await behaviour.Handle(
                new PropertyReadRequest(),
                _ =>
                {
                    nextCalled = true;

                    return Task.FromResult(Result<string>.Success("handled"));
                },
                CancellationToken.None
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);

        nextCalled.ShouldBeFalse();
    }

    [Test]
    public async Task KnownEffectiveCapabilityShouldAllowTheHandler()
    {
        _accessService
            .Setup(service =>
                service.HasCapabilityAsync(
                    ActorId,
                    Capabilities.PropertyRead,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        var result = await behaviour.Handle(
            new PropertyReadRequest(),
            _ => Task.FromResult(Result<string>.Success("handled")),
            CancellationToken.None
        );

        result.Value.ShouldBe("handled");
    }

    [Test]
    public async Task AuditedRequestShouldPersistSafeDeniedDecisionBeforeHandlerRuns()
    {
        var actor = new AuditActorSnapshot(
            AuditActorKind.User,
            ActorId,
            [new AuditActorRole("Reader")],
            Array.Empty<string>()
        );
        _accessService
            .Setup(service =>
                service.GetAccessSnapshotAsync(ActorId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(actor);
        var behaviour = CreateBehaviour<AuditedPropertyRequest>();

        (
            await behaviour.Handle(
                new AuditedPropertyRequest(ResourceId, "sensitive-payload"),
                _ => Task.FromResult(Result<string>.Success("handled")),
                CancellationToken.None
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);

        _auditService.Verify(
            service =>
                service.WriteDeniedAsync(
                    It.Is<AuditEventDraft>(draft =>
                        draft.Actor == actor
                        && draft.Action == "property.update"
                        && draft.ResourceId == ResourceId
                        && draft.ReasonCode == AuditReasonCode.MissingCapability
                        && draft.Changes.Count == 0
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task ProtectedRequestShouldRequireAnAuthenticatedUser()
    {
        _user.SetupGet(user => user.Id).Returns((Guid?)null);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        (
            await behaviour.Handle(
                new PropertyReadRequest(),
                _ => Task.FromResult(Result<string>.Success("handled")),
                CancellationToken.None
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Unauthenticated);
    }

    [Test]
    public async Task PropertyRequestShouldResolveOnlyRequestedContextWithoutGlobalCapabilityUnion()
    {
        _accessService
            .Setup(service =>
                service.GetPropertyAccessAsync(ActorId, ResourceId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PropertyAccess>.Success(
                    new PropertyAccess(
                        ResourceId,
                        "Local",
                        [Capabilities.PropertyRead],
                        [Capabilities.PropertyRead],
                        Guid.NewGuid(),
                        false
                    )
                )
            );
        var result = await CreateBehaviour<ContextReadRequest>()
            .Handle(
                new ContextReadRequest(ResourceId),
                _ => Task.FromResult(Result<string>.Success("handled")),
                CancellationToken.None
            );
        result.Value.ShouldBe("handled");
        _accessService.Verify(
            service =>
                service.GetPropertyAccessAsync(ActorId, ResourceId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _accessService.VerifyNoOtherCalls();
        _currentAccess.UserId.ShouldBe(ActorId);
        _currentAccess.Property.Role.ShouldBe("Local");
        _currentAccess.AuditActor.Roles.Single().Name.ShouldBe("Local");
        Should.Throw<InvalidOperationException>(() => _currentAccess.Scope);
    }

    [Test]
    public async Task CollectionRequestShouldReadTheScopeOfItsCapabilityOnce()
    {
        var scope = new PropertyScope(false, new HashSet<Guid> { ResourceId });
        _accessService
            .Setup(service =>
                service.GetPropertyScopeAsync(
                    ActorId,
                    Capabilities.PropertyRead,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(scope);
        var result = await CreateBehaviour<CollectionReadRequest>()
            .Handle(
                new CollectionReadRequest(),
                _ => Task.FromResult(Result<string>.Success("handled")),
                CancellationToken.None
            );
        result.Value.ShouldBe("handled");
        _currentAccess.Scope.ShouldBeSameAs(scope);
        _accessService.Verify(
            service =>
                service.GetPropertyScopeAsync(
                    ActorId,
                    Capabilities.PropertyRead,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task PropertyRequestWithoutAuthoritativeContextShouldFailClosed()
    {
        (
            await CreateBehaviour<MissingContextRequest>()
                .Handle(
                    new MissingContextRequest(),
                    _ => Task.FromResult(Result<string>.Success("handled")),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public void AccessAdministrationAndOwnerBusinessKeysShouldNotBePropertyEligible()
    {
        CapabilityCatalog.IsPropertyEligible(Capabilities.AccessUsersManage).ShouldBeFalse();
        CapabilityCatalog.IsPropertyEligible(Capabilities.AccessRolesManage).ShouldBeFalse();

        foreach (var key in CapabilityCatalog.OwnerOnlyKeys)
        {
            CapabilityCatalog.IsPropertyEligible(key).ShouldBeFalse();
        }

        CapabilityCatalog.IsPropertyEligible("unknown.capability").ShouldBeFalse();
    }

    [Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
    private sealed record ContextReadRequest(Guid PropertyId) : IPropertyRequest;

    [Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
    private sealed record MissingContextRequest;

    [Test]
    public async Task MixedScopesShouldNeverUsePropertyManagementGrantsAsGlobalAuthority()
    {
        _accessService
            .Setup(service =>
                service.GetPropertyAccessAsync(ActorId, ResourceId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PropertyAccess>.Success(
                    new PropertyAccess(
                        ResourceId,
                        "Local admin",
                        [Capabilities.PropertyRead, Capabilities.AccessUsersManage],
                        [Capabilities.PropertyRead, Capabilities.AccessUsersManage],
                        Guid.NewGuid(),
                        false
                    )
                )
            );
        _accessService
            .Setup(service =>
                service.GetAccessSnapshotAsync(ActorId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new AuditActorSnapshot(AuditActorKind.User, ActorId, [], []));
        (
            await CreateBehaviour<MixedScopeRequest>()
                .Handle(
                    new MixedScopeRequest(ResourceId),
                    _ => Task.FromResult(Result<string>.Success("handled")),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
    }

    [Test]
    public async Task HiddenPropertyMutationShouldWriteMinimizedDeniedAuditAndRemainNotFound()
    {
        _accessService
            .Setup(service =>
                service.GetPropertyAccessAsync(ActorId, ResourceId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PropertyAccess>.Failure(
                    new ApplicationError(
                        ApplicationErrorKind.NotFound,
                        denialReasonCode: AuditReasonCode.TargetNotFound
                    )
                )
            );
        _accessService
            .Setup(service =>
                service.GetAccessSnapshotAsync(ActorId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new AuditActorSnapshot(AuditActorKind.User, ActorId, [], []));
        (
            await CreateBehaviour<MixedScopeRequest>()
                .Handle(
                    new MixedScopeRequest(ResourceId),
                    _ => Task.FromResult(Result<string>.Success("handled")),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        _auditService.Verify(
            service =>
                service.WriteDeniedAsync(
                    It.Is<AuditEventDraft>(draft =>
                        draft.PropertyId == ResourceId
                        && draft.ReasonCode == AuditReasonCode.TargetNotFound
                        && draft.Changes.Count == 0
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
    [Authorize(Capabilities.AccessUsersManage, AuthorizationScope.Global)]
    private sealed record MixedScopeRequest(Guid PropertyId) : IPropertyRequest, IAuditedRequest
    {
        public AuditOperationDefinition AuditOperation =>
            new("access.mixed", "Property", [], requiredCapability: Capabilities.AccessUsersManage);

        public string AuditAction => "access.mixed";

        public string AuditResourceType => "Property";

        public Guid? AuditResourceId => PropertyId;

        public Guid? AuditPropertyId => PropertyId;

        public string? AuditWorkflowReference => null;
    }

    private AuthorizationBehaviour<TRequest, Result<string>> CreateBehaviour<TRequest>()
        where TRequest : notnull
    {
        return new AuthorizationBehaviour<TRequest, Result<string>>(
            _user.Object,
            _accessService.Object,
            _auditService.Object,
            new AuditRecorder(
                new AuditCatalog([], AuditVisibilityRequirement.Owner),
                Mock.Of<IAuditEventWriter>(),
                _currentAccess,
                new AuditScope(),
                NullLogger<AuditRecorder>.Instance
            ),
            _currentAccess
        );
    }

    [Authorize(Capabilities.PropertyRead)]
    private sealed record PropertyReadRequest;

    [Authorize(Capabilities.PropertyRead, AuthorizationScope.PropertyCollection)]
    private sealed record CollectionReadRequest;

    private sealed record UnmarkedRequest;

    [Authorize("unknown.capability")]
    private sealed record UnknownCapabilityRequest;

    [Authorize(Capabilities.PropertyManage)]
    private sealed record AuditedPropertyRequest(Guid ResourceId, string SensitivePayload)
        : IAuditedRequest
    {
        public AuditOperationDefinition AuditOperation =>
            PropertyAuditDefinitions.For(AuditActions.UpdateProperty);

        public string AuditAction => "property.update";

        public string AuditResourceType => "Property";

        public Guid? AuditResourceId => ResourceId;

        public Guid? AuditPropertyId => null;

        public string? AuditWorkflowReference => null;
    }
}
