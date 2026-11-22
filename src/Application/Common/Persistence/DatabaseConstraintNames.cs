namespace BHMS_Backend.Application.Common.Persistence;

public static class DatabaseConstraintNames
{
    public const string RoomNormalizedCodeUnique = "UX_Rooms_PropertyId_NormalizedCode";
    public const string RoleNameUnique = "RoleNameIndex";
    public const string UserNameUnique = "UserNameIndex";
    public const string PropertyNormalizedCodeUnique = "UX_Properties_NormalizedCode";
    public const string BuildingNormalizedCodeUnique = "UX_Buildings_PropertyId_NormalizedCode";
    public const string TenantDocumentNumberUnique = "UX_Tenants_IdentityDocumentNormalizedNumber";
    public const string ContractCodeUnique = "UX_Contracts_Code";
    public const string ContractOneActivePerRoom = "UX_Contracts_RoomId_Active";
    public const string DepositOnePerContract = "UX_ContractDeposits_ContractId_Open";
    public const string FloorNormalizedCodeUnique = "UX_Floors_BuildingId_NormalizedCode";
}
