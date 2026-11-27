using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AccessAuditMappingTests
{
    private static readonly Guid s_property = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string RoleName = "Manager";

    [Test]
    public void AllOperationsShouldPreserveApprovedPayloadsAndPassGateway()
    {
        Verify(
            AuditAction.ReplaceUserAccess,
            AccessAuditEvents.UserAccess(new(true, []), new(false, [new(s_property, RoleName)])),
            [
                new("IsGlobalOwner", "True", "False"),
                new("Assignments", "", $"{s_property:D}:{RoleName}:"),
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
    }

    [Test]
    public void SnapshotsShouldOwnReadOnlyCopies()
    {
        var assignments = new List<PropertyAccessAssignment> { new(s_property, RoleName) };
        var user = new UserAccessAuditSnapshot(false, assignments);
        assignments.Clear();

        user.Assignments.Single().ShouldBe(new(s_property, RoleName));
        Should.Throw<NotSupportedException>(() =>
            ((IList<PropertyAccessAssignment>)user.Assignments).Clear()
        );

        Verify(
            AuditAction.ReplaceUserAccess,
            AccessAuditEvents.UserAccess(user, new(false, [])),
            [
                new("IsGlobalOwner", "False", "False"),
                new("Assignments", $"{s_property:D}:{RoleName}:", ""),
            ]
        );
    }

    private static void Verify(
        string action,
        AuditFieldChange[] changes,
        AuditFieldChange[] expected
    )
    {
        changes.ShouldBe(expected);
        var operation = new AccessAuditDefinitions().Definition(action);
        var validated = ValidatedAuditEvent.Prepare(
            new AuditEventDraft(
                AuditActorSnapshot.System,
                operation.Action,
                null,
                operation.ResourceType,
                s_property,
                operation.GlobalOnly ? null : s_property,
                null,
                changes
            ),
            AuditOutcome.Succeeded,
            new AuditCatalog([new AccessAuditDefinitions()], AccessAuditDefinitions.RoleRead)
        );
        validated.Draft.Action.ShouldBe(action);
        validated.Draft.Changes.ShouldBe(expected);
    }
}
