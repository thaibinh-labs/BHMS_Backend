using System.Globalization;
using System.Reflection;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Application.Users.Auditing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditVisibilityTests
{
    private static readonly Guid s_property = Guid.NewGuid();

    // Independent inventory of the fields emitted by the current producers.
    private static IEnumerable<TestCaseData> ProducerCases()
    {
        yield return Case(AuditAction.BootstrapOwner, "User", "IsActive,Role");
        yield return Case(
            AuditAction.CreateUser,
            "User",
            "IsActive,IsGlobalOwner,Profile,Assignments"
        );
        yield return Case(AuditAction.UpdateUserProfile, "User", "DisplayName");
        yield return Case(AuditAction.SetUserStatus, "User", "IsActive");
        yield return Case(AuditAction.ResetUserPassword, "User", "");
        yield return Case(AuditAction.ChangeUserPassword, "User", "");
        yield return Case(AuditAction.ReplaceUserAccess, "User", "IsGlobalOwner,Assignments");
        yield return Case(AuditAction.ResetDevelopmentAccess, "User", "DeactivatedStaffIds");
        yield return Case(AuditAction.ReplacePropertyAccess, "User", "RoleId,Grants");
        yield return Case(AuditAction.CreateRole, "Role", "Capabilities");
        yield return Case(AuditAction.SetRoleCapabilities, "Role", "Capabilities,IsActive");
        yield return Case(AuditAction.CreateProperty, "Property", "Code,Status");
        yield return Case(AuditAction.UpdateProperty, "Property", "Name,Address,Description");
        yield return Case(AuditAction.DeactivateProperty, "Property", "Status");
        yield return Case(AuditAction.ReactivateProperty, "Property", "Status");
        yield return Case(AuditAction.CreateBuilding, "Building", "Code,Status");
        yield return Case(AuditAction.UpdateBuilding, "Building", "Name");
        yield return Case(AuditAction.DeactivateBuilding, "Building", "Status");
        yield return Case(AuditAction.ReactivateBuilding, "Building", "Status");
        yield return Case(AuditAction.CreateFloor, "Floor", "Code,Status");
        yield return Case(AuditAction.CreateRoom, "Room", "Code,Status");
        yield return Case(
            AuditAction.UpdateRoom,
            "Room",
            "TypeLabel,Area,CurrentRentalAmount,Capacity,BuildingId,FloorId"
        );
        yield return Case(AuditAction.DeactivateRoom, "Room", "Status");
        yield return Case(AuditAction.ReactivateRoom, "Room", "Status");
        yield return Case(AuditAction.CreateTenant, "Tenant", "HasIdentityDocument");
        yield return Case(
            AuditAction.UpdateTenant,
            "Tenant",
            "ChangedFields,PreviousDocumentNumber"
        );
        yield return Case(AuditAction.LinkTenant, "Tenant", "");
        yield return Case(AuditAction.EndTenantLink, "Tenant", "");
        yield return Case(AuditAction.SetTenantAttachment, "Tenant", "Side");
        yield return Case(AuditAction.RemoveTenantAttachment, "Tenant", "Side");
        yield return Case(AuditAction.UpdateFloor, "Floor", "Name,DisplayOrder");
        yield return Case(AuditAction.DeactivateFloor, "Floor", "Status");
        yield return Case(AuditAction.ReactivateFloor, "Floor", "Status");
    }

    private static TestCaseData Case(string action, string resource, string fields) =>
        new(action, resource, fields);

    [TestCaseSource(nameof(ProducerCases))]
    public void EveryProducerShouldHaveOnlyItsDeclaredFields(
        string action,
        string resource,
        string names
    )
    {
        var catalog = Catalog();
        var projector = new AuditReadProjector(catalog);
        var expected = names.Split(',', StringSplitOptions.RemoveEmptyEntries);
        catalog.Find(action, resource)!.Fields.Keys.Order().ShouldBe(expected.Order());
        var changes = expected
            .Select(name => new AuditFieldChange(
                name,
                null,
                name switch
                {
                    "Profile" => "Created",
                    "DisplayName" => "Changed",
                    "Address" or "Description" => "set",
                    "Side" => "front",
                    _ => "value",
                }
            ))
            .Append(new("Unexpected", "private", "private"))
            .ToArray();
        var detail = projector.Detail(Stored(action, resource, changes), Reader(owner: true)).Value;
        detail
            .Changes.Where(change => change.Name != "Unexpected")
            .All(change => !change.IsRedacted)
            .ShouldBeTrue();
        detail.Changes.Last().IsRedacted.ShouldBeTrue();
        detail.Changes.Last().Before.ShouldBeNull();
        detail.Changes.Last().After.ShouldBeNull();
    }

    [Test]
    public void CatalogMetadataShouldCoverAllCurrentActionConstants()
    {
        var catalog = Catalog();
        var actions = typeof(AuditAction)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal);
        catalog.Options.Actions.Select(option => option.Code).ShouldBe(actions);
        catalog
            .Options.ResourceTypes.Select(option => option.Code)
            .ShouldBe(
                new[]
                {
                    "Building",
                    "Contract",
                    "Floor",
                    "Property",
                    "Role",
                    "Room",
                    "Tenant",
                    "User",
                }
            );
        catalog
            .Options.Outcomes.Select(option => option.Code)
            .ShouldBe(new[] { "Succeeded", "Denied" });
    }

    [TestCase("en")]
    [TestCase("vi-VN")]
    public void MetadataShouldUseEnglishLabelsWithoutChangingCodesOrOrdering(string culture)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var options = Catalog().Options;
            foreach (var option in options.Actions)
            {
                option.Label.ShouldNotBeNullOrWhiteSpace();
                option.Label.ShouldNotBe(option.Code);
            }

            foreach (
                var field in typeof(AuditResourceType).GetFields(
                    BindingFlags.Public | BindingFlags.Static
                )
            )
            {
                var code = (string)field.GetRawConstantValue()!;
                options
                    .ResourceTypes.Single(option => option.Code == code)
                    .Label.ShouldNotBeNullOrWhiteSpace();
            }

            options
                .Actions.Select(option => option.Code)
                .ShouldBe(
                    options.Actions.Select(option => option.Code).Order(StringComparer.Ordinal)
                );
            options
                .ResourceTypes.Select(option => option.Code)
                .ShouldBe(
                    options
                        .ResourceTypes.Select(option => option.Code)
                        .Order(StringComparer.Ordinal)
                );
            options
                .Actions.Single(option => option.Code == "room.update")
                .Label.ShouldBe("Update room");
            options
                .Actions.Single(option => option.Code == "access.property.replace")
                .Label.ShouldBe("Replace property access");
            options
                .ResourceTypes.Single(option => option.Code == "User")
                .Label.ShouldBe("User account");
            options.Outcomes.Select(option => option.Label).ShouldBe(["Succeeded", "Denied"]);
            options.ActorKinds.Select(option => option.Label).ShouldBe(["User", "System"]);
            AuditDisplayLabels.Action("historical.unknown").ShouldBe("historical.unknown");
            AuditDisplayLabels.ResourceType("HistoricalResource").ShouldBe("HistoricalResource");
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [TestCase(AuditAction.CreateProperty, "Property", false)]
    [TestCase(AuditAction.UpdateProperty, "Property", false)]
    [TestCase(AuditAction.DeactivateProperty, "Property", true)]
    [TestCase(AuditAction.ReactivateProperty, "Property", true)]
    [TestCase(AuditAction.CreateBuilding, "Building", false)]
    [TestCase(AuditAction.UpdateBuilding, "Building", false)]
    [TestCase(AuditAction.DeactivateBuilding, "Building", true)]
    [TestCase(AuditAction.ReactivateBuilding, "Building", true)]
    [TestCase(AuditAction.CreateFloor, "Floor", false)]
    [TestCase(AuditAction.UpdateFloor, "Floor", false)]
    [TestCase(AuditAction.DeactivateFloor, "Floor", true)]
    [TestCase(AuditAction.ReactivateFloor, "Floor", true)]
    public void OnlyDeclaredReferenceProducersShouldExposeStoredReference(
        string action,
        string resource,
        bool visible
    )
    {
        var summary = new AuditReadProjector(Catalog()).Summary(Stored(action, resource, []).Event);
        summary.ResourceReference.ShouldBe(visible ? "P-1" : null);
    }

    [TestCase("audit", false, false, false)]
    [TestCase("property.read", true, false, false)]
    [TestCase("property.manage", false, false, true)]
    [TestCase("access.users.manage", false, true, false)]
    [TestCase("access.roles.manage", false, false, false)]
    public void FieldAndReasonRequirementsShouldFollowTheCurrentPropertyContext(
        string capability,
        bool propertyValues,
        bool memberValues,
        bool hierarchyReason
    )
    {
        var projector = new AuditReadProjector(Catalog());
        var reader = Reader(capability);
        var update = projector
            .Detail(
                Stored(
                    AuditAction.UpdateProperty,
                    "Property",
                    [
                        new("Name", "prior", "next"),
                        new("Code", null, "P-1"),
                        new("Status", "active", "inactive"),
                    ]
                ),
                reader
            )
            .Value;
        update.Changes[0].IsRedacted.ShouldBe(!propertyValues);
        update.Changes[1].IsRedacted.ShouldBeTrue();
        update.Changes[2].IsRedacted.ShouldBeTrue();
        update.IsBusinessReasonRedacted.ShouldBeTrue();
        update.Event.ResourceReference.ShouldBeNull();
        var lifecycle = projector
            .Detail(
                Stored(
                    AuditAction.DeactivateProperty,
                    "Property",
                    [new("Status", "active", "inactive")]
                ),
                reader
            )
            .Value;
        lifecycle.Changes[0].IsRedacted.ShouldBeFalse();
        lifecycle.IsBusinessReasonRedacted.ShouldBe(!hierarchyReason);
        lifecycle.Event.ResourceReference.ShouldBe("P-1");
        var member = projector
            .Detail(
                Stored(
                    AuditAction.ReplacePropertyAccess,
                    "User",
                    [new("Grants", null, Capabilities.AuditRead)]
                ),
                reader
            )
            .Value;
        member.Changes[0].IsRedacted.ShouldBe(!memberValues);
        var role = projector
            .Detail(
                Stored(
                    AuditAction.SetRoleCapabilities,
                    "Role",
                    [new("Capabilities", null, Capabilities.PropertyRead)]
                ),
                reader
            )
            .Value;
        role.Changes[0]
            .IsRedacted.ShouldBe(
                capability is not (Capabilities.AccessRolesManage or Capabilities.AccessUsersManage)
            );
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UnknownOrMismatchedEventsShouldRedactValuesAndSnapshotsEvenForOwner(bool owner)
    {
        var projector = new AuditReadProjector(Catalog());
        foreach (
            var (action, resource) in new[]
            {
                ("future.action", "Property"),
                (AuditAction.UpdateProperty, "Floor"),
            }
        )
        {
            var stored = WithActor(Stored(action, resource, [new("Name", "private", "private")]));
            var detail = projector
                .Detail(stored, Reader(Capabilities.AccessRolesManage, owner))
                .Value;
            detail.Event.Action.ShouldBe(action);
            detail.Event.ResourceReference.ShouldBeNull();
            detail.Changes[0].IsRedacted.ShouldBeTrue();
            detail.BusinessReason.ShouldBeNull();
            detail.Actor.Roles.Single().Id.ShouldBe(stored.Actor.Roles.Single().Id);
            detail.Actor.Roles.Single().Name.ShouldBeEmpty();
            detail.Actor.Capabilities.ShouldBeEmpty();
            detail.IsActorAccessRedacted.ShouldBeTrue();
        }
    }

    [TestCase(AuditAction.UpdateProperty, "Property", "Address", "set")]
    [TestCase(AuditAction.UpdateProperty, "Property", "Description", "unset")]
    [TestCase(AuditAction.CreateUser, "User", "Profile", "Created")]
    [TestCase(AuditAction.UpdateUserProfile, "User", "DisplayName", "Changed")]
    public void MinimizedMarkersShouldNeverExposeUnexpectedStoredValues(
        string action,
        string resource,
        string field,
        string marker
    )
    {
        var projector = new AuditReadProjector(Catalog());
        projector
            .Detail(Stored(action, resource, [new(field, null, marker)]), Reader(owner: true))
            .Value.Changes[0]
            .IsRedacted.ShouldBeFalse();

        foreach (
            var change in new[]
            {
                new AuditFieldChange(field, "private", marker),
                new(field, marker, "private"),
            }
        )
        {
            var result = projector
                .Detail(Stored(action, resource, [change]), Reader(owner: true))
                .Value.Changes[0];
            result.IsRedacted.ShouldBeTrue();
            result.Before.ShouldBeNull();
            result.After.ShouldBeNull();
        }
    }

    [TestCase("audit", false)]
    [TestCase(Capabilities.AccessUsersManage, true)]
    [TestCase(Capabilities.AccessRolesManage, true)]
    public void ActorRedactionShouldDistinguishHiddenFilteredAndEmptySnapshots(
        string capability,
        bool canRead
    )
    {
        var projector = new AuditReadProjector(Catalog());
        var reader = Reader(capability);
        var stored = WithActor(Stored(AuditAction.UpdateBuilding, "Building", []));
        var detail = projector.Detail(stored, reader).Value;
        detail.Actor.Roles.Single().Name.ShouldBe(canRead ? "Historical role" : string.Empty);
        detail.Actor.Capabilities.Count.ShouldBe(canRead ? 1 : 0);
        detail.IsActorAccessRedacted.ShouldBeTrue(); // Unknown key is filtered even for administrators.
        var knownOnly = stored with
        {
            Actor = stored.Actor with { Capabilities = [Capabilities.PropertyRead] },
        };
        projector.Detail(knownOnly, reader).Value.IsActorAccessRedacted.ShouldBe(!canRead);
        projector
            .Detail(knownOnly, Reader(owner: true))
            .Value.IsActorAccessRedacted.ShouldBeFalse();
        projector
            .Detail(stored with { Actor = new("User", stored.Actor.Id, [], []) }, reader)
            .Value.IsActorAccessRedacted.ShouldBeFalse();
    }

    [Test]
    public void ReaderContextShouldRejectAnotherPropertyOrMissingAuditAccess()
    {
        var projector = new AuditReadProjector(Catalog());
        var stored = Stored(AuditAction.UpdateProperty, "Property", []);
        projector
            .Detail(
                stored,
                new(false, Guid.NewGuid(), [Capabilities.AuditRead, Capabilities.PropertyRead])
            )
            .Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        projector
            .Detail(stored, new(false, s_property, [Capabilities.PropertyRead]))
            .Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        projector
            .Detail(stored with { Event = stored.Event with { PropertyId = null } }, Reader())
            .Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        projector
            .Detail(
                stored with
                {
                    Event = stored.Event with { PropertyId = null },
                },
                Reader(owner: true)
            )
            .Value.Event.PropertyId.ShouldBeNull();
    }

    [Test]
    public void DuplicateDefinitionsAndFieldsShouldBeRejected()
    {
        var definition = new AuditOperationDefinition("sample.action", "Sample", []);
        Should.Throw<ArgumentException>(() =>
            new AuditContractCatalog(
                [new SampleProvider(definition), new SampleProvider(definition)],
                AuditVisibilityRequirement.Denied
            )
        );
        Should.Throw<ArgumentException>(() =>
            new AuditOperationDefinition(
                "sample.action",
                "Sample",
                [
                    new("Value", AuditVisibilityRequirement.Owner),
                    new("Value", AuditVisibilityRequirement.AuditReader),
                ]
            )
        );
    }

    [TestCase("actor")]
    [TestCase("reason")]
    [TestCase("field")]
    public void UnknownCapabilityRequirementsShouldBeRejected(string location)
    {
        var unknown = AuditVisibilityRequirement.OwnerOrAnyCapability("unknown.capability");
        var definition = new AuditOperationDefinition(
            "sample.action",
            "Sample",
            location == "field" ? [new("Value", unknown)] : [],
            businessReason: location == "reason" ? unknown : null
        );
        Should.Throw<ArgumentException>(() =>
            new AuditContractCatalog(
                [new SampleProvider(definition)],
                location == "actor" ? unknown : AuditVisibilityRequirement.Denied
            )
        );
    }

    [Test]
    public void AnAdditionalModuleShouldWorkWithoutChangingTheProjector()
    {
        var definition = new AuditOperationDefinition(
            "sample.action",
            "Sample",
            [new("Value", AuditVisibilityRequirement.AuditReader)],
            hasSafeResourceReference: true
        );
        var catalog = new AuditContractCatalog(
            [new SampleProvider(definition)],
            AuditVisibilityRequirement.Owner
        );
        var result = new AuditReadProjector(catalog)
            .Detail(Stored("sample.action", "Sample", [new("Value", null, "visible")]), Reader())
            .Value;
        result.Changes[0].After.ShouldBe("visible");
        result.Event.ResourceReference.ShouldBe("P-1");
        catalog.Options.Actions.Single().Code.ShouldBe("sample.action");
    }

    private static AuditContractCatalog Catalog() =>
        new(
            [
                new PropertyAuditDefinitions(),
                new BuildingAuditDefinitions(),
                new FloorAuditDefinitions(),
                new RoomAuditDefinitions(),
                new TenantAuditDefinitions(),
                new ContractAuditDefinitions(),
                new UserAuditDefinitions(),
                new AccessAuditDefinitions(),
            ],
            AccessAuditDefinitions.RoleRead
        );

    private static AuditReaderContext Reader(string? capability = null, bool owner = false) =>
        new(
            owner,
            s_property,
            capability is null or "audit"
                ? [Capabilities.AuditRead]
                : [Capabilities.AuditRead, capability]
        );

    private static AuditStoredDetail Stored(
        string action,
        string resource,
        AuditFieldChange[] changes
    ) =>
        new(
            new(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                "User",
                Guid.NewGuid(),
                action,
                resource,
                Guid.NewGuid(),
                s_property,
                "P-1",
                "Succeeded",
                null,
                null
            ),
            null,
            new("User", Guid.NewGuid(), [], []),
            changes,
            "Reason",
            "trace"
        );

    private static AuditStoredDetail WithActor(AuditStoredDetail stored) =>
        stored with
        {
            Actor = stored.Actor with
            {
                Roles = [new(Guid.NewGuid(), "Historical role")],
                Capabilities = [Capabilities.PropertyRead, "unknown.capability"],
            },
        };

    private sealed class SampleProvider(params AuditOperationDefinition[] definitions)
        : IAuditDefinitionProvider
    {
        public IEnumerable<AuditOperationDefinition> Definitions => definitions;
    }
}
