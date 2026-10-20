using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class PropertyMutationOutcomeTests
{
    [TestCase("property-create")]
    [TestCase("property-update")]
    [TestCase("property-status")]
    [TestCase("building-create")]
    [TestCase("building-update")]
    [TestCase("building-status")]
    [TestCase("floor-create")]
    [TestCase("floor-update")]
    [TestCase("floor-status")]
    [TestCase("room-create")]
    public async Task CapabilityRejectionShouldCleanUpBeforeWritingOneDenialWithoutSaving(
        string operation
    )
    {
        var probe = new Probe();
        var result = await probe.RunAsync(operation);

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        probe.Events.ShouldBe(["rollback", "dispose", "clear", "denial"]);
        probe.Context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        probe.Transaction.Verify(
            transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        probe.Audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
        probe.Audit.Verify(
            audit =>
                audit.WriteDeniedAsync(
                    It.Is<AuditEventDraft>(draft =>
                        draft.ReasonCode == AuditReasonCode.MissingCapability
                    ),
                    probe.Token
                ),
            Times.Once
        );
    }

    [TestCase("property-create")]
    [TestCase("property-update")]
    [TestCase("property-status")]
    [TestCase("building-create")]
    [TestCase("building-update")]
    [TestCase("building-status")]
    [TestCase("floor-create")]
    [TestCase("floor-update")]
    [TestCase("floor-status")]
    [TestCase("room-create")]
    public async Task IndependentDenialFailureShouldPropagateEvenIfClassifierWouldRecognizeIt(
        string operation
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Independent audit failure.");
        probe
            .Audit.Setup(audit => audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), probe.Token))
            .ThrowsAsync(failure);
        probe
            .Classifier.Setup(classifier => classifier.IsSerializationFailure(failure))
            .Returns(true);

        (
            await Should.ThrowAsync<InvalidOperationException>(() => probe.RunAsync(operation))
        ).ShouldBeSameAs(failure);
        probe.Classifier.Verify(
            classifier => classifier.IsSerializationFailure(It.IsAny<Exception>()),
            Times.Never
        );
        probe.Context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        probe.Transaction.Verify(
            transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [TestCase("property-status")]
    [TestCase("building-create")]
    public async Task UnexpectedInvalidOperationShouldRemainExceptional(string operation)
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Unexpected adapter failure.");
        probe
            .Access.Setup(access => access.GetAccessSnapshotAsync(probe.ActorId, probe.Token))
            .ThrowsAsync(failure);
        probe
            .Access.Setup(access =>
                access.GetPropertyAccessAsync(probe.ActorId, probe.PropertyId, probe.Token)
            )
            .ThrowsAsync(failure);
        probe
            .Classifier.Setup(classifier => classifier.IsSerializationFailure(failure))
            .Returns(false);

        (
            await Should.ThrowAsync<InvalidOperationException>(() => probe.RunAsync(operation))
        ).ShouldBeSameAs(failure);
        probe.Audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        probe.Transaction.Verify(
            transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [TestCase("property-create")]
    [TestCase("property-update")]
    [TestCase("property-status")]
    [TestCase("building-create")]
    [TestCase("building-update")]
    [TestCase("building-status")]
    [TestCase("floor-create")]
    [TestCase("floor-update")]
    [TestCase("floor-status")]
    [TestCase("room-create")]
    public async Task SerializationDuringAuthorizationShouldReturnOneNeutralConflict(
        string operation
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Synthetic serialization failure.");
        probe
            .Access.Setup(access => access.GetAccessSnapshotAsync(probe.ActorId, probe.Token))
            .ThrowsAsync(failure);
        probe
            .Access.Setup(access =>
                access.GetPropertyAccessAsync(probe.ActorId, probe.PropertyId, probe.Token)
            )
            .ThrowsAsync(failure);
        probe
            .Classifier.Setup(classifier => classifier.IsSerializationFailure(failure))
            .Returns(true);

        var result = await probe.RunAsync(operation);

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.DenialReasonCode.ShouldBeNull();
        probe.Events.ShouldBe(["rollback", "dispose", "clear"]);
        probe.Context.Verify(
            context => context.BeginSerializableTransactionAsync(probe.Token),
            Times.Once
        );
        probe.Context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        probe.Audit.VerifyNoOtherCalls();
    }

    private sealed class Probe
    {
        public readonly Guid ActorId = Guid.NewGuid();
        public readonly Guid PropertyId = Guid.NewGuid();
        public readonly CancellationToken Token = new(canceled: false);
        public readonly List<string> Events = [];
        public readonly Mock<IApplicationDbContext> Context = new(MockBehavior.Strict);
        public readonly Mock<IApplicationTransaction> Transaction = new(MockBehavior.Strict);
        public readonly Mock<IAccessService> Access = new(MockBehavior.Strict);
        public readonly Mock<IAuditService> Audit = new(MockBehavior.Strict);
        public readonly Mock<IDatabaseExceptionClassifier> Classifier = new(MockBehavior.Strict);
        private readonly Mock<IUser> _user = new(MockBehavior.Strict);
        private readonly Mock<IPropertyScopeResolver> _scope = new(MockBehavior.Strict);
        private readonly Mock<IMapper> _mapper = new(MockBehavior.Strict);

        public Probe()
        {
            _user.SetupGet(user => user.Id).Returns(ActorId);
            Classifier
                .Setup(classifier =>
                    classifier.IsUniqueConstraintViolation(
                        It.IsAny<Exception>(),
                        It.IsAny<string>()
                    )
                )
                .Returns(false);
            Classifier
                .Setup(classifier => classifier.IsOptimisticConcurrency(It.IsAny<Exception>()))
                .Returns(false);
            Classifier
                .Setup(classifier => classifier.IsSerializationFailure(It.IsAny<Exception>()))
                .Returns(false);
            Classifier
                .Setup(classifier => classifier.IsDeadlock(It.IsAny<Exception>()))
                .Returns(false);
            Context
                .Setup(context => context.BeginSerializableTransactionAsync(Token))
                .ReturnsAsync(Transaction.Object);
            Transaction
                .Setup(transaction => transaction.RollbackAsync(CancellationToken.None))
                .Callback(() => Events.Add("rollback"))
                .Returns(Task.CompletedTask);
            Transaction
                .Setup(transaction => transaction.DisposeAsync())
                .Callback(() => Events.Add("dispose"))
                .Returns(ValueTask.CompletedTask);
            Context.Setup(context => context.ClearTracking()).Callback(() => Events.Add("clear"));
            Access
                .Setup(access => access.GetAccessSnapshotAsync(ActorId, Token))
                .ReturnsAsync(new AuditActorSnapshot(AuditActorKind.User, ActorId, [], []));
            Access
                .Setup(access => access.GetPropertyAccessAsync(ActorId, PropertyId, Token))
                .ReturnsAsync(
                    Result<PropertyAccess>.Success(
                        new PropertyAccess(PropertyId, null, null, [], [], [], Guid.NewGuid(), true)
                    )
                );
            Audit
                .Setup(audit => audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), Token))
                .Callback(() => Events.Add("denial"))
                .Returns(Task.CompletedTask);
        }

        public async Task<IApplicationResult> RunAsync(string operation) =>
            operation switch
            {
                "property-create" => await new CreatePropertyCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    Classifier.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(new CreatePropertyCommand("P", "Property", null, null), Token),
                "property-update" => await new UpdatePropertyCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    _scope.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(new UpdatePropertyCommand(PropertyId, "Property", null, null, 1), Token),
                "property-status" => await new SetPropertyStatusCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    _scope.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(new SetPropertyStatusCommand(PropertyId, false, "Reason", 1), Token),
                "building-create" => await new CreateBuildingCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    Classifier.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(new CreateBuildingCommand(PropertyId, "B", "Building"), Token),
                "building-update" => await new UpdateBuildingCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new UpdateBuildingCommand(PropertyId, Guid.NewGuid(), "Building", 1),
                    Token
                ),
                "building-status" => await new SetBuildingStatusCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new SetBuildingStatusCommand(PropertyId, Guid.NewGuid(), false, "Reason", 1),
                    Token
                ),
                "floor-create" => await new CreateFloorCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    Classifier.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new CreateFloorCommand(PropertyId, Guid.NewGuid(), "F", "Floor", null),
                    Token
                ),
                "room-create" => await new CreateRoomCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    Classifier.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new CreateRoomCommand(
                        PropertyId,
                        null,
                        null,
                        "R",
                        "Studio",
                        null,
                        0,
                        1,
                        "available"
                    ),
                    Token
                ),
                "floor-update" => await new UpdateFloorCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new UpdateFloorCommand(
                        PropertyId,
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        "Floor",
                        null,
                        1
                    ),
                    Token
                ),
                "floor-status" => await new SetFloorStatusCommandHandler(
                    Context.Object,
                    _user.Object,
                    Access.Object,
                    Audit.Object,
                    _mapper.Object,
                    new MutationExecutor(Context.Object, Classifier.Object, Audit.Object)
                ).Handle(
                    new SetFloorStatusCommand(
                        PropertyId,
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        false,
                        "Reason",
                        1
                    ),
                    Token
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(operation)),
            };
    }
}
