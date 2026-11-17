namespace BHMS_Backend.Domain.Tenants;

public static class TenantGender
{
    public const string Male = "male";
    public const string Female = "female";
    public const string Other = "other";
    public const string Unspecified = "unspecified";

    public static IReadOnlyList<string> All { get; } = [Male, Female, Other, Unspecified];

    public static bool IsValid(string? value) => value is not null && All.Contains(value);
}
