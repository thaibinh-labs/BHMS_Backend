using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AccessAuditMappingTests
{
    private static readonly Guid s_property = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid s_role = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Test]
    public void AllOperationsShouldPreserveApprovedPayloadsAndPassGateway()
    {
        Verify(
            AuditAction.ReplaceUserAccess,
            AccessAuditEvents.UserAccess(new(true, []), new(false, [new(s_property, s_role)])),
            [
                new("IsGlobalOwner", "True", "False"),
                new("Assignments", "", $"{s_property:D}:{s_role:D}:"),
            ]
        );
        Verify(
            AuditAction.CreateRole,
            AccessAuditEvents.RoleCreated([]),
            [new("Capabilities", null, "")]
        );
        Verify(
            AuditAction.SetRoleCapabilities,
            AccessAuditEvents.RoleChanged(
                new([Capabilities.PropertyRead], true),
                new(
                    [Capabilities.PropertyRead, Capabilities.AuditRead, Capabilities.AuditRead],
                    false
                )
            ),
            [
                new("Capabilities", "property.read", "audit.read,audit.read,property.read"),
                new("IsActive", "True", "False"),
            ]
        );
    }

    [Test]
    public void UnchangedStatesShouldStillEmitEveryFixedField()
    {
        var user = new UserAccessAuditSnapshot(false, []);
        Verify(
            AuditAction.ReplaceUserAccess,
            AccessAuditEvents.UserAccess(user, user),
            [new("IsGlobalOwner", "False", "False"), new("Assignments", "", "")]
        );
        var role = new RoleAuditSnapshot([], true);
        Verify(
            AuditAction.SetRoleCapabilities,
            AccessAuditEvents.RoleChanged(role, role),
            [new("Capabilities", "", ""), new("IsActive", "True", "True")]
        );
    }

    [Test]
    public void SnapshotsShouldOwnReadOnlyCopies()
    {
        var capabilities = new List<string> { Capabilities.PropertyRead };
        var assignments = new List<PropertyAccessAssignment> { new(s_property, s_role) };
        var user = new UserAccessAuditSnapshot(false, assignments);
        var role = new RoleAuditSnapshot(capabilities, true);
        capabilities.Clear();
        assignments.Clear();

        user.Assignments.Single().ShouldBe(new(s_property, s_role));
        role.Capabilities.ShouldBe([Capabilities.PropertyRead]);
        Should.Throw<NotSupportedException>(() => ((IList<string>)role.Capabilities).Clear());
        Should.Throw<NotSupportedException>(() =>
            ((IList<PropertyAccessAssignment>)user.Assignments).Clear()
        );

        Verify(
            AuditAction.ReplaceUserAccess,
            AccessAuditEvents.UserAccess(user, new(false, [])),
            [
                new("IsGlobalOwner", "False", "False"),
                new("Assignments", $"{s_property:D}:{s_role:D}:", ""),
            ]
        );
        Verify(
            AuditAction.SetRoleCapabilities,
            AccessAuditEvents.RoleChanged(role, new([], false)),
            [new("Capabilities", "property.read", ""), new("IsActive", "True", "False")]
        );
    }

    [Test]
    public void CreationFactoryShouldEncodeValuesBeforeSourceCollectionsChange()
    {
        var capabilities = new List<string> { Capabilities.PropertyRead };
        var created = AccessAuditEvents.RoleCreated(capabilities);
        capabilities.Clear();

        Verify(AuditAction.CreateRole, created, [new("Capabilities", null, "property.read")]);
    }

    private static void Verify(
        string action,
        AuditFieldChange[] changes,
        AuditFieldChange[] expected
    )
    {
        changes.ShouldBe(expected);
        var operation = AccessAuditDefinitions.For(action);
        var writer = new Mock<IAuditEventWriter>();
        var service = new ApplicationAuditService(
            new AuditContractCatalog(
                [new AccessAuditDefinitions()],
                AccessAuditDefinitions.RoleRead
            ),
            writer.Object,
            NullLogger<ApplicationAuditService>.Instance
        );
        service.StageSucceeded(
            AuditEventFactory.Succeeded(
                operation,
                AuditActorSnapshot.System,
                s_role,
                operation.GlobalOnly ? null : s_property,
                changes
            )
        );
        writer.Verify(
            value =>
                value.StageSucceeded(
                    It.Is<ValidatedAuditEvent>(audit =>
                        audit.Draft.Action == action && audit.Draft.Changes.SequenceEqual(expected)
                    )
                ),
            Times.Once
        );
    }
}
