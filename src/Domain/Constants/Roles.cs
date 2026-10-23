namespace BHMS_Backend.Domain.Constants;

public static class Roles
{
    public const string Owner = "Owner";
    public const string Manager = "Manager";
    public const string CashierAccountant = "CashierAccountant";

    public static IReadOnlyList<string> DefaultProfiles { get; } =
    [Owner, Manager, CashierAccountant];
}
