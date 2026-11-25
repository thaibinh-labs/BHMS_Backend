namespace BHMS_Backend.Application.Access;

/// <summary>Names of the unique indexes a handler turns into a business error. The index
/// configuration and the handler share these, so a rename cannot drift apart.</summary>
public static class AccessConstraintNames
{
    public const string RoleNameUnique = "RoleNameIndex";
    public const string UserNameUnique = "UserNameIndex";
}
