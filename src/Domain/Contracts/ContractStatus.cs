using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Contracts;

public enum ContractStatus
{
    Draft,
    PendingSignature,
    Active,
    Ended,
    Cancelled,
}

public static class ContractStatusValues
{
    public const string Draft = "draft";
    public const string PendingSignature = "pending_signature";
    public const string Active = StatusValues.Active;
    public const string Ended = "ended";
    public const string Cancelled = "cancelled";

    public static IReadOnlyList<string> All { get; } =
    [Draft, PendingSignature, Active, Ended, Cancelled];
}

public static class ContractStatusExtensions
{
    public static string ToCanonicalValue(this ContractStatus status) =>
        status switch
        {
            ContractStatus.Draft => ContractStatusValues.Draft,
            ContractStatus.PendingSignature => ContractStatusValues.PendingSignature,
            ContractStatus.Active => ContractStatusValues.Active,
            ContractStatus.Ended => ContractStatusValues.Ended,
            ContractStatus.Cancelled => ContractStatusValues.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static ContractStatus FromCanonicalValue(string value) =>
        TryFromCanonicalValue(value, out var status)
            ? status
            : throw new ArgumentException("Unknown Contract status.", nameof(value));

    public static bool TryFromCanonicalValue(string? value, out ContractStatus status)
    {
        switch (value)
        {
            case ContractStatusValues.Draft:
                status = ContractStatus.Draft;
                return true;
            case ContractStatusValues.PendingSignature:
                status = ContractStatus.PendingSignature;
                return true;
            case ContractStatusValues.Active:
                status = ContractStatus.Active;
                return true;
            case ContractStatusValues.Ended:
                status = ContractStatus.Ended;
                return true;
            case ContractStatusValues.Cancelled:
                status = ContractStatus.Cancelled;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
