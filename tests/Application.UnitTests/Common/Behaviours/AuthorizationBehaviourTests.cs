using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Auditing;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public class AuthorizationBehaviourTests
{
    private static readonly Guid ActorId = Guid.Parse("019b629d-8a20-7000-8000-000000000042");
    private static readonly Guid RoleId = Guid.Parse("019b629d-8a20-7000-8000-000000000001");
    private static readonly Guid ResourceId = Guid.Parse("019b629d-8a20-7000-8000-000000000007");

    private readonly Mock<IUser> _user = new();
    private readonly Mock<IAccessService> _accessService = new();
    private readonly Mock<IAuditService> _auditService = new();

    [SetUp]
    public void SetUp()
    {
        _user.Reset();
        _accessService.Reset();
        _auditService.Reset();
        _user.SetupGet(user => user.Id).Returns(ActorId);
    }

    [Test]
    public async Task UnknownCapabilityShouldBeDeniedWithoutConsultingPersistence()
    {
        var nextCalled = false;
        var behaviour = CreateBehaviour<UnknownCapabilityRequest>();

        await Should.ThrowAsync<ForbiddenAccessException>(() => behaviour.Handle(
            new UnknownCapabilityRequest(),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult("handled");
            },
            CancellationToken.None));

        nextCalled.ShouldBeFalse();
        _accessService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task MissingCapabilityShouldBeDeniedBeforeHandlerRuns()
    {
        var nextCalled = false;
        _accessService
            .Setup(service => service.HasCapabilityAsync(
                ActorId,
                Capabilities.PropertyRead,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        await Should.ThrowAsync<ForbiddenAccessException>(() => behaviour.Handle(
            new PropertyReadRequest(),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult("handled");
            },
            CancellationToken.None));

        nextCalled.ShouldBeFalse();
    }

    [Test]
    public async Task KnownEffectiveCapabilityShouldAllowTheHandler()
    {
        _accessService
            .Setup(service => service.HasCapabilityAsync(
                ActorId,
                Capabilities.PropertyRead,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        var result = await behaviour.Handle(
            new PropertyReadRequest(),
            _ => Task.FromResult("handled"),
            CancellationToken.None);

        result.ShouldBe("handled");
    }

    [Test]
    public async Task AuditedRequestShouldPersistSafeDeniedDecisionBeforeHandlerRuns()
    {
        var actor = new AuditActorSnapshot(
            AuditActorKind.User,
            ActorId,
            [new AuditActorRole(RoleId, "Reader")],
            Array.Empty<string>());
        _accessService
            .Setup(service => service.GetAccessSnapshotAsync(
                ActorId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(actor);
        var behaviour = CreateBehaviour<AuditedPropertyRequest>();

        await Should.ThrowAsync<ForbiddenAccessException>(() => behaviour.Handle(
            new AuditedPropertyRequest(ResourceId, "sensitive-payload"),
            _ => Task.FromResult("handled"),
            CancellationToken.None));

        _auditService.Verify(service => service.WriteDeniedAsync(
            It.Is<AuditEventDraft>(draft =>
                draft.Actor == actor
                && draft.Action == "property.update"
                && draft.ResourceId == ResourceId
                && draft.ReasonCode == AuditReasonCode.MissingCapability
                && draft.Changes.Count == 0),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProtectedRequestShouldRequireAnAuthenticatedUser()
    {
        _user.SetupGet(user => user.Id).Returns((Guid?)null);
        var behaviour = CreateBehaviour<PropertyReadRequest>();

        await Should.ThrowAsync<UnauthorizedAccessException>(() => behaviour.Handle(
            new PropertyReadRequest(),
            _ => Task.FromResult("handled"),
            CancellationToken.None));
    }

    private AuthorizationBehaviour<TRequest, string> CreateBehaviour<TRequest>()
        where TRequest : notnull
    {
        return new AuthorizationBehaviour<TRequest, string>(
            _user.Object,
            _accessService.Object,
            _auditService.Object);
    }

    [Authorize(Capabilities.PropertyRead)]
    private sealed record PropertyReadRequest;

    [Authorize("unknown.capability")]
    private sealed record UnknownCapabilityRequest;

    [Authorize(Capabilities.PropertyManage)]
    private sealed record AuditedPropertyRequest(
        Guid ResourceId,
        string SensitivePayload) : IAuditedRequest
    {
        public string AuditAction => "property.update";
        public string AuditResourceType => "Property";
        public Guid? AuditResourceId => ResourceId;
        public Guid? AuditPropertyId => null;
        public string? AuditWorkflowReference => null;
    }
}
