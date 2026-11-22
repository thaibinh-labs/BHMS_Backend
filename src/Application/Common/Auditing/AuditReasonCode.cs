namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditReasonCode
{
    public const string RoomDuplicateCode = "room.duplicate_code";
    public const string RoomConcurrencyConflict = "room.concurrency_conflict";
    public const string RoomLifecycleConflict = "room.lifecycle_conflict";
    public const string ContractConcurrencyConflict = "contract.concurrency_conflict";
    public const string ContractLifecycleConflict = "contract.lifecycle_conflict";
    public const string ContractRoomInactive = "contract.room_inactive";
    public const string ContractHolderNotEligible = "contract.holder_not_eligible";
    public const string ContractSubmitIncomplete = "contract.submit_incomplete";
    public const string TenantDuplicateDocument = "tenant.duplicate_document";
    public const string TenantConcurrencyConflict = "tenant.concurrency_conflict";
    public const string TenantAlreadyLinked = "tenant.already_linked";
    public const string TenantLastLink = "tenant.last_link";
    public const string TenantOwnerOnly = "tenant.owner_only";
    public const string TenantNoDocument = "tenant.no_document";
    public const string PropertyDuplicateCode = "property.duplicate_code";
    public const string BuildingDuplicateCode = "building.duplicate_code";
    public const string FloorDuplicateCode = "floor.duplicate_code";
    public const string PropertyConcurrencyConflict = "property.concurrency_conflict";
    public const string BuildingConcurrencyConflict = "building.concurrency_conflict";
    public const string FloorConcurrencyConflict = "floor.concurrency_conflict";
    public const string DuplicateRole = "access.duplicate_role";
    public const string AccessConcurrencyConflict = "access.concurrency_conflict";
    public const string UserCredentialRejected = "identity.credential_rejected";
    public const string UserDuplicateLogin = "identity.duplicate_login";
    public const string UserConcurrencyConflict = "identity.concurrency_conflict";
    public const string UserIdentityRejected = "identity.identity_rejected";
    public const string MissingCapability = "access.missing_capability";
    public const string GrantBeyondActor = "access.grant_beyond_actor";
    public const string UnknownCapability = "access.unknown_capability";
    public const string ProtectedOwner = "access.protected_owner";
    public const string LastActiveOwner = "access.last_active_owner";
    public const string SelfAssignment = "access.self_assignment";
    public const string TargetNotFound = "access.target_not_found";
    public const string InvalidAssignment = "access.invalid_assignment";
    public const string GlobalPropertyScopeRequired = "access.global_property_scope_required";
    public const string GrantBeyondPropertyScope = "access.grant_beyond_property_scope";
    public const string InactiveProperty = "access.inactive_property";
    public const string PropertyLifecycleConflict = "property.lifecycle_conflict";
    public const string HierarchyParentInactive = "hierarchy.parent_inactive";
    public const string HierarchyActiveDescendants = "hierarchy.active_descendants";
    public const string BuildingLifecycleConflict = "building.lifecycle_conflict";
    public const string FloorLifecycleConflict = "floor.lifecycle_conflict";
}
