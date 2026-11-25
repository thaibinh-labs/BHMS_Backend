namespace BHMS_Backend.Application.Contracts;

/// <summary>Names of the unique indexes a handler turns into a business error. The index
/// configuration and the handler share these, so a rename cannot drift apart.</summary>
public static class ContractConstraintNames
{
    public const string ContractCodeUnique = "UX_Contracts_Code";
    public const string ContractOneActivePerRoom = "UX_Contracts_RoomId_Active";
    public const string DepositOnePerContract = "UX_ContractDeposits_ContractId_Open";
}
