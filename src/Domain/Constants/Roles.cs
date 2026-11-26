namespace BHMS_Backend.Domain.Constants;

public static class Roles
{
    public const string Owner = "Owner";
    public const string Manager = "Manager";
    public const string CashierAccountant = "CashierAccountant";

    public static IReadOnlyList<string> DefaultProfiles { get; } =
    [Owner, Manager, CashierAccountant];

    /// <summary>The roles a staff membership at one Property can hold.</summary>
    public static IReadOnlyList<string> PropertyRoles { get; } = [Manager, CashierAccountant];
}
