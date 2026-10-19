using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class HierarchyAuditDefinitionTests
{
    private static IEnumerable<TestCaseData> OperationCases()
    {
        yield return new(
            "Property",
            AuditAction.CreateProperty,
            "Code,Status",
            Capabilities.PropertyCreate,
            false,
            false
        );
        yield return new(
            "Property",
            AuditAction.UpdateProperty,
            "Name,Address,Description",
            Capabilities.PropertyManage,
            true,
            false
        );
        yield return new(
            "Property",
            AuditAction.DeactivateProperty,
            "Status",
            Capabilities.PropertyCreate,
            false,
            true
        );
        yield return new(
            "Property",
            AuditAction.ReactivateProperty,
            "Status",
            Capabilities.PropertyCreate,
            false,
            true
        );
        yield return new(
            "Building",
            AuditAction.CreateBuilding,
            "Code,Status",
            Capabilities.PropertyManage,
            false,
            false
        );
        yield return new(
            "Building",
            AuditAction.UpdateBuilding,
            "Name",
            Capabilities.PropertyManage,
            true,
            false
        );
        yield return new(
            "Building",
            AuditAction.DeactivateBuilding,
            "Status",
            Capabilities.PropertyManage,
            false,
            true
        );
        yield return new(
            "Building",
            AuditAction.ReactivateBuilding,
            "Status",
            Capabilities.PropertyManage,
            false,
            true
        );
        yield return new(
            "Floor",
            AuditAction.CreateFloor,
            "Code,Status",
            Capabilities.PropertyManage,
            false,
            false
        );
        yield return new(
            "Floor",
            AuditAction.UpdateFloor,
            "Name,DisplayOrder",
            Capabilities.PropertyManage,
            true,
            false
        );
        yield return new(
            "Floor",
            AuditAction.DeactivateFloor,
            "Status",
            Capabilities.PropertyManage,
            false,
            true
        );
        yield return new(
            "Floor",
            AuditAction.ReactivateFloor,
            "Status",
            Capabilities.PropertyManage,
            false,
            true
        );
    }

    [TestCaseSource(nameof(OperationCases))]
    public void OperationsShouldPreserveResourceOwnedContracts(
        string resource,
        string action,
        string fields,
        string capability,
        bool variable,
        bool lifecycle
    )
    {
        var (provider, resolve) = Owner(resource);
        var definition = resolve(action);
        provider.Definitions.Count().ShouldBe(4);
        provider.Definitions.Single(value => value.Action == action).ShouldBeSameAs(definition);
        definition.Action.ShouldBe(action);
        definition.ResourceType.ShouldBe(resource);
        definition.RequiredCapability.ShouldBe(capability);
        definition.Fields.Keys.Order().ShouldBe(fields.Split(',').Order());
        definition.VariableFields.ShouldBe(variable);
        definition.RequiresProperty.ShouldBeTrue();
        definition.GlobalOnly.ShouldBeFalse();
        definition.RequiresReason.ShouldBe(lifecycle);
        definition.AllowsReason.ShouldBe(lifecycle);
        definition.RequiresReference.ShouldBe(lifecycle);
        definition.AllowsReference.ShouldBe(lifecycle);
        definition.HasSafeResourceReference.ShouldBe(lifecycle);

        foreach (var field in definition.Fields.Values)
        {
            var publicField = field.Name is "Code" or "Status";
            field
                .Visibility.CapabilityKeys.Order()
                .ShouldBe(publicField ? [] : new[] { Capabilities.PropertyRead });
            field.Visibility.Allows(Reader()).ShouldBe(publicField);
            field.Visibility.Allows(Reader(Capabilities.PropertyRead)).ShouldBeTrue();
            field.Visibility.Allows(Reader(Capabilities.PropertyManage)).ShouldBe(publicField);
            field.Visibility.Allows(Reader(owner: true)).ShouldBeTrue();
            field
                .Visibility.Allows(new(false, Guid.NewGuid(), [Capabilities.PropertyRead]))
                .ShouldBeFalse();
            field.AcceptsWrite(null).ShouldBeTrue();
            field.AcceptsAfterWrite(null).ShouldBe(field.Name == "DisplayOrder");
        }

        definition
            .BusinessReason.CapabilityKeys.Order()
            .ShouldBe(lifecycle ? new[] { Capabilities.PropertyManage } : []);
        definition.BusinessReason.Allows(Reader()).ShouldBeFalse();
        definition.BusinessReason.Allows(Reader(Capabilities.PropertyRead)).ShouldBeFalse();
        definition.BusinessReason.Allows(Reader(Capabilities.PropertyManage)).ShouldBe(lifecycle);
        definition.BusinessReason.Allows(Reader(owner: true)).ShouldBe(lifecycle);
    }

    [TestCase("Property")]
    [TestCase("Building")]
    [TestCase("Floor")]
    public void ProvidersShouldRejectForeignAndUnknownActions(string resource)
    {
        var (_, resolve) = Owner(resource);
        var foreign = Providers()
            .SelectMany(provider => provider.Definitions)
            .Where(definition => definition.ResourceType != resource)
            .Select(definition => definition.Action);
        foreach (var action in foreign.Append("unknown.action"))
        {
            Should
                .Throw<AuditContractViolationException>(() => resolve(action))
                .Kind.ShouldBe(AuditContractViolationKind.UnknownOperation);
        }
    }

    [Test]
    public void CatalogShouldResolveEachOperationOnceAndPreserveFilterOptions()
    {
        var providers = Providers();
        var definitions = providers.SelectMany(provider => provider.Definitions).ToArray();
        definitions.Length.ShouldBe(12);
        definitions
            .Select(value => (value.Action, value.ResourceType))
            .Distinct()
            .Count()
            .ShouldBe(12);
        var catalog = new AuditContractCatalog(providers, AuditVisibilityRequirement.Owner);
        foreach (var definition in definitions)
        {
            catalog.Find(definition.Action, definition.ResourceType).ShouldBeSameAs(definition);
        }

        var expectedActions = new[]
        {
            AuditAction.CreateProperty,
            AuditAction.UpdateProperty,
            AuditAction.DeactivateProperty,
            AuditAction.ReactivateProperty,
            AuditAction.CreateBuilding,
            AuditAction.UpdateBuilding,
            AuditAction.DeactivateBuilding,
            AuditAction.ReactivateBuilding,
            AuditAction.CreateFloor,
            AuditAction.UpdateFloor,
            AuditAction.DeactivateFloor,
            AuditAction.ReactivateFloor,
        }.Order(StringComparer.Ordinal);
        catalog.Options.Actions.Select(option => option.Code).ShouldBe(expectedActions);
        catalog
            .Options.ResourceTypes.Select(option => option.Code)
            .ShouldBe(["Building", "Floor", "Property"]);
        catalog.Options.Outcomes.Select(option => option.Code).ShouldBe(["Succeeded", "Denied"]);
        catalog.Options.ActorKinds.Select(option => option.Code).ShouldBe(["User", "System"]);
        Should.Throw<ArgumentException>(() =>
            new AuditContractCatalog(
                [.. providers, new BuildingAuditDefinitions()],
                AuditVisibilityRequirement.Owner
            )
        );
    }

    private static IAuditDefinitionProvider[] Providers() =>
        [
            new PropertyAuditDefinitions(),
            new BuildingAuditDefinitions(),
            new FloorAuditDefinitions(),
        ];

    private static (
        IAuditDefinitionProvider Provider,
        Func<string, AuditOperationDefinition> Resolve
    ) Owner(string resource) =>
        resource switch
        {
            "Property" => (new PropertyAuditDefinitions(), PropertyAuditDefinitions.For),
            "Building" => (new BuildingAuditDefinitions(), BuildingAuditDefinitions.For),
            "Floor" => (new FloorAuditDefinitions(), FloorAuditDefinitions.For),
            _ => throw new ArgumentOutOfRangeException(nameof(resource)),
        };

    private static AuditReaderContext Reader(string? capability = null, bool owner = false) =>
        new(
            owner,
            Guid.NewGuid(),
            capability is null ? [Capabilities.AuditRead] : [Capabilities.AuditRead, capability]
        );
}
