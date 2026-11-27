using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditRecorderTests
{
    private const string Update = "recorder.update";
    private const string Create = "recorder.create";
    private const string Own = "recorder.own";
    private const string PropertyChange = "recorder.property";

    private static readonly AuditField<string?> s_name = new(
        "Name",
        AuditVisibilityRequirement.AuditReader,
        value => value,
        _ => true,
        allowNullAfter: true
    );

    private readonly Guid _actor = Guid.NewGuid();
    private Writer _writer = null!;
    private AuditScope _scope = null!;
    private AuditRecorder _recorder = null!;

    [SetUp]
    public void SetUp()
    {
        _writer = new();
        _scope = new();
        var access = new CurrentAccess();
        access.SetUser(_actor);
        access.SetAuditActor(new(AuditActorKind.User, _actor, [new("Owner")], ["property.manage"]));
        var catalog = new AuditCatalog(
            [new TestDefinitions()],
            AuditVisibilityRequirement.Owner,
            typeof(AuditRecorderTests).Assembly
        );
        _recorder = new(catalog, _writer, access, _scope, NullLogger<AuditRecorder>.Instance);
    }

    [Test]
    public void SuccessShouldReadResourcePropertyAndReasonFromTheCommand()
    {
        var room = Guid.NewGuid();
        var property = Guid.NewGuid();
        _scope.Change(s_name.Change("Old", "New"));

        _recorder.Succeeded(new UpdateRoom(property, room, "  Renamed  "));

        var draft = _writer.Staged.ShouldHaveSingleItem().Draft;
        draft.Action.ShouldBe(Update);
        draft.ResourceType.ShouldBe(AuditResourceType.Room);
        draft.ResourceId.ShouldBe(room);
        draft.PropertyId.ShouldBe(property);
        draft.BusinessReason.ShouldBe("Renamed");
        draft.RequiredCapability.ShouldBe(Capabilities.PropertyManage);
        draft.Actor.Id.ShouldBe(_actor);
        draft.Changes.ShouldBe([new AuditFieldChange("Name", "Old", "New")]);
        draft.ResourceReference.ShouldBeNull();
        draft.WorkflowReference.ShouldBeNull();
    }

    [Test]
    public void SuccessShouldTakeTheResourceReferenceAndWorkflowFromTheScope()
    {
        var room = Guid.NewGuid();
        _scope.Resource(room, "R101");
        _scope.Workflow("room-setup:1");
        _scope.Change(s_name.Change(null, "R101"));

        _recorder.Succeeded(new CreateRoom(Guid.NewGuid()));

        var draft = _writer.Staged.ShouldHaveSingleItem().Draft;
        draft.ResourceId.ShouldBe(room);
        draft.ResourceReference.ShouldBe("R101");
        draft.WorkflowReference.ShouldBe("room-setup:1");
    }

    [Test]
    public void APropertyResourceShouldBeItsOwnProperty()
    {
        var property = Guid.NewGuid();

        _recorder.Succeeded(new ChangeProperty(property));

        _writer.Staged.ShouldHaveSingleItem().Draft.PropertyId.ShouldBe(property);
    }

    [Test]
    public void ASkippedRequestShouldRecordNothingAndLeaveTheScopeClean()
    {
        _scope.Skip();
        _scope.Change(s_name.Change("Old", "New"));

        _recorder.Succeeded(new UpdateRoom(Guid.NewGuid(), Guid.NewGuid(), "Same"));
        _writer.Staged.ShouldBeEmpty();

        _recorder.Succeeded(new UpdateRoom(Guid.NewGuid(), Guid.NewGuid(), "Next"));
        _writer.Staged.ShouldHaveSingleItem().Draft.Changes.ShouldBeEmpty();
    }

    [Test]
    public async Task ADenialShouldCarryOnlyTheResourcePropertyAndReasonCode()
    {
        var room = Guid.NewGuid();
        var property = Guid.NewGuid();
        _scope.Change(s_name.Change("Old", "New"));

        await _recorder.Denied(
            new UpdateRoom(property, room, "Renamed"),
            AuditReasonCode.MissingCapability,
            CancellationToken.None
        );

        var denied = _writer.Denied.ShouldHaveSingleItem();
        denied.Outcome.ShouldBe(AuditOutcome.Denied);
        denied.Draft.ResourceId.ShouldBe(room);
        denied.Draft.PropertyId.ShouldBe(property);
        denied.Draft.ReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        denied.Draft.BusinessReason.ShouldBeNull();
        denied.Draft.Changes.ShouldBeEmpty();
    }

    [Test]
    public async Task AnOwnAccountDenialShouldNameTheActor()
    {
        await _recorder.Denied(
            new ChangeOwnAccount(),
            AuditReasonCode.UserCredentialRejected,
            CancellationToken.None
        );

        var draft = _writer.Denied.ShouldHaveSingleItem().Draft;
        draft.ResourceId.ShouldBe(_actor);
        draft.PropertyId.ShouldBeNull();
        draft.RequiredCapability.ShouldBeNull();
    }

    [Test]
    public void ASystemEventShouldHaveTheSystemActor()
    {
        var user = Guid.NewGuid();

        _recorder.System(Own, AuditResourceType.User, user, []);

        var draft = _writer.Staged.ShouldHaveSingleItem().Draft;
        draft.Actor.Kind.ShouldBe(AuditActorKind.System);
        draft.Actor.Id.ShouldBeNull();
        draft.ResourceId.ShouldBe(user);
    }

    [Test]
    public void AnInvalidEventShouldBeRejectedAndClearTheScope()
    {
        _scope.Change(new AuditFieldChange("Unknown", null, "x"));

        Should
            .Throw<AuditContractViolationException>(() =>
                _recorder.Succeeded(new UpdateRoom(Guid.NewGuid(), Guid.NewGuid(), "Renamed"))
            )
            .Kind.ShouldBe(AuditContractViolationKind.Fields);
        Should
            .Throw<AuditContractViolationException>(() =>
                _recorder.Succeeded(new CreateRoom(Guid.NewGuid()))
            )
            .Kind.ShouldBe(AuditContractViolationKind.Metadata);
        _writer.Staged.ShouldBeEmpty();
    }

    [Test]
    public void ARequestThatIsNotAuditedShouldBeAWiringError()
    {
        _recorder.IsAudited(new NotAudited()).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => _recorder.Succeeded(new NotAudited()));
    }

    private sealed class TestDefinitions : IAuditDefinitionProvider
    {
        public IEnumerable<AuditOperationDefinition> Definitions =>
            [
                new(
                    Update,
                    AuditResourceType.Room,
                    [s_name],
                    requiredCapability: Capabilities.PropertyManage,
                    variableFields: true,
                    allowsReason: true,
                    requiresProperty: true
                ),
                new(
                    Create,
                    AuditResourceType.Room,
                    [s_name],
                    requiredCapability: Capabilities.PropertyManage,
                    allowsReference: true
                ),
                new(
                    PropertyChange,
                    AuditResourceType.Property,
                    [],
                    requiredCapability: Capabilities.PropertyManage
                ),
                new(Own, AuditResourceType.User, [], globalOnly: true),
            ];
    }

    private sealed class Writer : IAuditEventWriter
    {
        public List<ValidatedAuditEvent> Staged { get; } = [];

        public List<ValidatedAuditEvent> Denied { get; } = [];

        public void StageSucceeded(ValidatedAuditEvent auditEvent) => Staged.Add(auditEvent);

        public Task WriteDeniedAsync(
            ValidatedAuditEvent auditEvent,
            CancellationToken cancellationToken = default
        )
        {
            Denied.Add(auditEvent);
            return Task.CompletedTask;
        }
    }

    [Audited(Update)]
    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record UpdateRoom(Guid PropertyId, Guid RoomId, string Reason)
        : ITransactionalRequest;

    [Audited(Create)]
    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record CreateRoom(Guid PropertyId) : ITransactionalRequest;

    [Audited(PropertyChange)]
    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record ChangeProperty(Guid PropertyId) : ITransactionalRequest;

    [Audited(Own, ResourceIsActor = true)]
    private sealed record ChangeOwnAccount : ITransactionalRequest;

    private sealed record NotAudited;
}
