namespace BHMS_Backend.Domain.Contracts;

/// <summary>From when rent is charged (BR-CONTRACT-008). Chosen explicitly, never inferred.</summary>
public static class ChargeStartBasis
{
    public const string ContractStart = "contract_start";
    public const string ActualMoveIn = "actual_move_in";

    public static IReadOnlyList<string> All { get; } = [ContractStart, ActualMoveIn];

    public static bool IsValid(string? value) => value is ContractStart or ActualMoveIn;
}
