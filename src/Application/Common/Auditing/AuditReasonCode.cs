namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditReasonCode
{
    public const string MissingCapability = "access.missing_capability";
    public const string GrantBeyondActor = "access.grant_beyond_actor";
    public const string UnknownCapability = "access.unknown_capability";
    public const string ProtectedOwner = "access.protected_owner";
    public const string LastActiveOwner = "access.last_active_owner";
    public const string SelfAssignment = "access.self_assignment";
    public const string TargetNotFound = "access.target_not_found";
    public const string InvalidAssignment = "access.invalid_assignment";
    public const string GlobalPropertyScopeRequired = "access.global_property_scope_required";
    public const string PropertyScopeBeyondActor = "access.property_scope_beyond_actor";
    public const string InactiveProperty = "access.inactive_property";
    public const string ActiveDescendants = "property.active_descendants";
    public const string InvalidLifecycleTransition = "property.invalid_lifecycle_transition";
}
