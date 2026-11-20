namespace BHMS_Backend.Domain.Tenants;

/// <summary>The two files an identity document may have, so a Tenant holds at most two.</summary>
public static class AttachmentSide
{
    public const string Front = "front";
    public const string Back = "back";

    public static IReadOnlyList<string> All { get; } = [Front, Back];

    public static bool IsValid(string? value) => value is not null && All.Contains(value);
}
