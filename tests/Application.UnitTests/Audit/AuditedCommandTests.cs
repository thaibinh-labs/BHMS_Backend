using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditedCommandTests
{
    private static readonly AuditOperationDefinition s_update = new(
        "test.update",
        AuditResourceType.Room,
        [],
        requiredCapability: Capabilities.PropertyManage,
        allowsReason: true
    );

    private static readonly AuditOperationDefinition s_reactivate = new(
        "test.reactivate",
        AuditResourceType.Room,
        [],
        requiredCapability: Capabilities.PropertyManage,
        requiresReason: true
    );

    private static readonly AuditOperationDefinition s_silent = new(
        "test.silent",
        AuditResourceType.Room,
        [],
        requiredCapability: Capabilities.PropertyManage
    );

    [Test]
    public void EveryTransactionalCommandShouldBeAuditedAndFollowTheConvention()
    {
        var catalog =
            Microsoft.Extensions.DependencyInjection.DependencyInjection.CreateAuditCatalog();
        var commands = typeof(ITransactionalRequest)
            .Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(ITransactionalRequest).IsAssignableFrom(type))
            .ToArray();

        commands.ShouldNotBeEmpty();
        foreach (var command in commands)
        {
            // Commands not yet moved to [Audited] are still audited by IAuditedRequest.
            (
                catalog.Command(command) is not null
                || typeof(IAuditedRequest).IsAssignableFrom(command)
            ).ShouldBeTrue(command.FullName);
        }
    }

    [Test]
    public void ACommandShouldExposeItsResourcePropertyReasonAndAction()
    {
        var command = Create(typeof(GoodCommand), new AuditedAttribute("test.update"));
        var resource = Guid.NewGuid();
        var property = Guid.NewGuid();
        var request = new GoodCommand(property, resource, "  Moved  ");

        command.Definition(request).ShouldBe(s_update);
        command.ResourceId(request).ShouldBe(resource);
        command.PropertyId(request).ShouldBe(property);
        command.Reason(request).ShouldBe("Moved");
        command.Reason(request with { Reason = "  " }).ShouldBeNull();
        command.Capability.ShouldBe(Capabilities.PropertyManage);
    }

    [Test]
    public void AReactivationShouldFollowTheReactivateFlag()
    {
        var command = Create(
            typeof(StatusCommand),
            new AuditedAttribute("test.update") { Reactivation = "test.reactivate" }
        );

        command.Definition(new StatusCommand(Guid.NewGuid(), true, "Back")).ShouldBe(s_reactivate);
        command.Definition(new StatusCommand(Guid.NewGuid(), false, "Gone")).ShouldBe(s_update);
    }

    [TestCase(typeof(GoodCommand), "test.unknown", null, false, "unknown action")]
    [TestCase(typeof(NotTransactionalCommand), "test.update", null, false, "not transactional")]
    [TestCase(typeof(GoodCommand), "test.update", "test.reactivate", false, "Reactivate flag")]
    [TestCase(typeof(StatusCommand), "test.update", null, false, "Reactivate flag")]
    [TestCase(typeof(GoodCommand), "test.update", null, true, "resource twice")]
    [TestCase(typeof(GoodCommand), "test.silent", null, false, "does not record")]
    [TestCase(typeof(NoReasonCommand), "test.reactivate", null, false, "requires one")]
    [TestCase(typeof(WrongCapabilityCommand), "test.update", null, false, "capability")]
    [TestCase(typeof(TextIdCommand), "test.update", null, false, "not a Guid")]
    public void ACommandThatBreaksTheConventionShouldBeRejected(
        Type type,
        string action,
        string? reactivation,
        bool resourceIsActor,
        string problem
    )
    {
        var audited = new AuditedAttribute(action)
        {
            Reactivation = reactivation,
            ResourceIsActor = resourceIsActor,
        };

        Should
            .Throw<InvalidOperationException>(() => Create(type, audited))
            .Message.ShouldContain(problem);
    }

    private static AuditedCommand Create(Type type, AuditedAttribute audited) =>
        AuditedCommand.Create(
            type,
            audited,
            action =>
                new[] { s_update, s_reactivate, s_silent }.SingleOrDefault(value =>
                    value.Action == action
                )
        );

    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record GoodCommand(Guid PropertyId, Guid RoomId, string? Reason)
        : ITransactionalRequest;

    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record StatusCommand(Guid RoomId, bool Reactivate, string Reason)
        : ITransactionalRequest;

    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record NotTransactionalCommand(Guid RoomId);

    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record NoReasonCommand(Guid RoomId) : ITransactionalRequest;

    [Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
    private sealed record WrongCapabilityCommand(Guid RoomId) : ITransactionalRequest;

    [Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
    private sealed record TextIdCommand(string RoomId) : ITransactionalRequest;
}
