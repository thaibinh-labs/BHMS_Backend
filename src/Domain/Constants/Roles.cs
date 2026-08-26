namespace BHMS_Backend.Domain.Constants;

public static class Roles
{
    public const string Owner = nameof(Owner);
    public const string Manager = nameof(Manager);
    public const string CashierAccountant = nameof(CashierAccountant);

    public static IReadOnlyList<string> DefaultProfiles { get; } =
    [
        Owner,
        Manager,
        CashierAccountant,
    ];
}
