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
            UserAccess(true, [], false, [new(s_property, RoleName)]),
            [
                new("IsGlobalOwner", "True", "False"),
                new("Assignments", "", $"{s_property:D}:{RoleName}:"),
            ]
        );
    }

    [Test]
    public void UnchangedStatesShouldStillEmitEveryFixedField()
    {
        Verify(
            AuditAction.ReplaceUserAccess,
            UserAccess(false, [], false, []),
            [new("IsGlobalOwner", "False", "False"), new("Assignments", "", "")]
        );
    }

    [Test]
    public void RemovedAssignmentsShouldMoveToTheBeforeValue()
    {
        Verify(
            AuditAction.ReplaceUserAccess,
            UserAccess(false, [new(s_property, RoleName)], false, []),
            [
                new("IsGlobalOwner", "False", "False"),
                new("Assignments", $"{s_property:D}:{RoleName}:", ""),
            ]
        );
    }

    private static AuditFieldChange[] UserAccess(
        bool wasOwner,
        PropertyAccessAssignment[] before,
        bool isOwner,
        PropertyAccessAssignment[] after
    ) =>
        [
            AccessAuditDefinitions.IsGlobalOwner.Change(wasOwner, isOwner),
            AccessAuditDefinitions.Assignments.Change(before, after),
        ];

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
            new AuditCatalog([new AccessAuditDefinitions()], AccessAuditDefinitions.ActorRead)
        );
        validated.Draft.Action.ShouldBe(action);
        validated.Draft.Changes.ShouldBe(expected);
    }
}
