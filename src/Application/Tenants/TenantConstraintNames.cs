namespace BHMS_Backend.Application.Tenants;

/// <summary>Names of the unique indexes a handler turns into a business error. The index
/// configuration and the handler share these, so a rename cannot drift apart.</summary>
public static class TenantConstraintNames
{
    public const string TenantDocumentNumberUnique = "UX_Tenants_IdentityDocumentNormalizedNumber";
}
