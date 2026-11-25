namespace BHMS_Backend.Application.Contracts;

/// <summary>Validation field keys that are not a property of the request, as the contract names them.</summary>
public static class ContractFields
{
    public const string PrimaryContractHolder = "PrimaryContractHolderTenantId";
    public const string CoTenants = "CoTenantIds";
    public const string Occupants = "Occupants";
    public const string Participants = "Participants";
    public const string DepositAmount = "Amount";
    public const string File = "File";
    public const string SignedOn = "SignedOn";
    public const string MoveInDate = "MoveInDate";
    public const string ActualEndDate = "ActualEndDate";
    public const string RoomTarget = "RoomTarget";
}
