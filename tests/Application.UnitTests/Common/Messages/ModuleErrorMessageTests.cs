using System.Globalization;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Application.Properties.Rooms;
using BHMS_Backend.Application.Users;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Messages;

public sealed class ModuleErrorMessageTests
{
    [Test]
    public void EveryModuleFactoryShouldTranslateOnlyPresentation()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var item in ModuleErrors())
            {
                var create = (Func<ApplicationError>)item.Arguments[0]!;
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
                var english = create();
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("vi");
                var vietnamese = create();
                vietnamese.Kind.ShouldBe(english.Kind);
                vietnamese.DenialReasonCode.ShouldBe(english.DenialReasonCode);
                vietnamese.CurrentVersion.ShouldBe(english.CurrentVersion);
                vietnamese.FieldErrors.Keys.ShouldBe(english.FieldErrors.Keys);
                vietnamese.SafeMessage.ShouldNotBeNullOrWhiteSpace();
                vietnamese.SafeMessage.ShouldNotBe(english.SafeMessage);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [TestCaseSource(nameof(ModuleErrors))]
    public void SemanticFactoriesShouldPreserveBaselineMessageKindAndAuditReason(
        Func<ApplicationError> create,
        ApplicationErrorKind kind,
        string expectedMessage,
        string expectedReason
    )
    {
        var error = create();
        error.Kind.ShouldBe(kind);
        error.SafeMessage.ShouldBe(expectedMessage);
        error.DenialReasonCode.ShouldBe(expectedReason);
        error.FieldErrors.ShouldBeEmpty();
        error.CurrentVersion.ShouldBeNull();
    }

    [TestCase("en")]
    public void SharedFactoriesShouldResolveRuntimeDefaultsAndPreserveNamedMetadata(string culture)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var omitted = ApplicationErrors.Concurrency(
                currentVersion: "17",
                denialReason: "explicit.reason"
            );
            var explicitNull = ApplicationErrors.Concurrency(
                message: null,
                currentVersion: "17",
                denialReason: "explicit.reason"
            );
            foreach (var error in new[] { omitted, explicitNull })
            {
                error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
                error.SafeMessage.ShouldBe("The resource changed concurrently. Reload and retry.");
                error.CurrentVersion.ShouldBe("17");
                error.DenialReasonCode.ShouldBe("explicit.reason");
            }
            ApplicationErrors.Concurrency().DenialReasonCode.ShouldBeNull();
            ApplicationErrors
                .Concurrency(message: "Explicit override.")
                .SafeMessage.ShouldBe("Explicit override.");
            var id = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
            ApplicationErrors
                .NotFound("Room", id)
                .SafeMessage.ShouldBe(
                    "Queried object 01234567-89ab-cdef-0123-456789abcdef was not found, Key: Room"
                );
            ApplicationErrors.NotFound("Room", id).DenialReasonCode.ShouldBeNull();
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    public static IEnumerable<TestCaseData> ModuleErrors()
    {
        yield return new TestCaseData(
            (Func<ApplicationError>)PropertyErrors.DuplicateCode,
            ApplicationErrorKind.Duplicate,
            "A Property with the same code already exists.",
            AuditReasonCode.PropertyDuplicateCode
        ).SetName("PropertyErrors.DuplicateCode preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)PropertyErrors.InvalidTransition,
            ApplicationErrorKind.Lifecycle,
            "The Property cannot make the requested lifecycle transition.",
            AuditReasonCode.PropertyLifecycleConflict
        ).SetName("PropertyErrors.InvalidTransition preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)PropertyErrors.ActiveDescendants,
            ApplicationErrorKind.Lifecycle,
            "Active descendants prevent Property deactivation.",
            AuditReasonCode.HierarchyActiveDescendants
        ).SetName("PropertyErrors.ActiveDescendants names its own reason");
        yield return new TestCaseData(
            (Func<ApplicationError>)BuildingErrors.DuplicateCode,
            ApplicationErrorKind.Duplicate,
            "A Building with the same code already exists in this Property.",
            AuditReasonCode.BuildingDuplicateCode
        ).SetName("BuildingErrors.DuplicateCode preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)BuildingErrors.ParentInactive,
            ApplicationErrorKind.Lifecycle,
            "The parent Property must be active.",
            AuditReasonCode.HierarchyParentInactive
        ).SetName("BuildingErrors.ParentInactive preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)BuildingErrors.ActiveDescendants,
            ApplicationErrorKind.Lifecycle,
            "Active descendants prevent Building deactivation.",
            AuditReasonCode.HierarchyActiveDescendants
        ).SetName("BuildingErrors.ActiveDescendants preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)BuildingErrors.InvalidTransition,
            ApplicationErrorKind.Lifecycle,
            "The Building cannot make the requested transition.",
            AuditReasonCode.BuildingLifecycleConflict
        ).SetName("BuildingErrors.InvalidTransition preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)FloorErrors.DuplicateCode,
            ApplicationErrorKind.Duplicate,
            "A Floor with the same code already exists in this Building.",
            AuditReasonCode.FloorDuplicateCode
        ).SetName("FloorErrors.DuplicateCode preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)FloorErrors.ParentsInactive,
            ApplicationErrorKind.Lifecycle,
            "The parent Property and Building must be active.",
            AuditReasonCode.HierarchyParentInactive
        ).SetName("FloorErrors.ParentsInactive preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)FloorErrors.ActiveRooms,
            ApplicationErrorKind.Lifecycle,
            "Active Rooms prevent Floor deactivation.",
            AuditReasonCode.HierarchyActiveDescendants
        ).SetName("FloorErrors.ActiveRooms preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)FloorErrors.InvalidTransition,
            ApplicationErrorKind.Lifecycle,
            "The Floor cannot make the requested transition.",
            AuditReasonCode.FloorLifecycleConflict
        ).SetName("FloorErrors.InvalidTransition preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)RoomErrors.DuplicateCode,
            ApplicationErrorKind.Duplicate,
            "A Room with the same code already exists in this Property.",
            AuditReasonCode.RoomDuplicateCode
        ).SetName("RoomErrors.DuplicateCode preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)RoomErrors.AncestorsInactive,
            ApplicationErrorKind.Lifecycle,
            "All selected Room ancestors must be active.",
            AuditReasonCode.HierarchyParentInactive
        ).SetName("RoomErrors.AncestorsInactive preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)RoomErrors.InvalidTransition,
            ApplicationErrorKind.Lifecycle,
            "The Room cannot make the requested lifecycle transition.",
            AuditReasonCode.RoomLifecycleConflict
        ).SetName("RoomErrors.InvalidTransition preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)AccessErrors.LastActiveOwner,
            ApplicationErrorKind.Lifecycle,
            "At least one active User must retain the protected Owner role.",
            AuditReasonCode.LastActiveOwner
        ).SetName("AccessErrors.LastActiveOwner preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)AccessErrors.ProtectedOwnerInvariant,
            ApplicationErrorKind.Lifecycle,
            "The protected Owner must remain active and retain critical administration capabilities.",
            AuditReasonCode.ProtectedOwner
        ).SetName("AccessErrors.ProtectedOwnerInvariant preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)UserAccountErrors.LastActiveOwner,
            ApplicationErrorKind.Lifecycle,
            "At least one active Owner must remain.",
            AuditReasonCode.LastActiveOwner
        ).SetName("UserAccountErrors.LastActiveOwner preserves C0 semantics");
        yield return new TestCaseData(
            (Func<ApplicationError>)UserAccountErrors.ReactivationRequiresAssignment,
            ApplicationErrorKind.Lifecycle,
            "Staff reactivation requires a valid readable Property assignment.",
            AuditReasonCode.InvalidAssignment
        ).SetName("UserAccountErrors.ReactivationRequiresAssignment preserves C0 semantics");
    }
}
