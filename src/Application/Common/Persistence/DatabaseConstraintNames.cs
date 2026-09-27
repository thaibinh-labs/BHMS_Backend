namespace BHMS_Backend.Application.Common.Persistence;

public static class DatabaseConstraintNames
{
    public const string PropertyNormalizedCodeUnique = "UX_Properties_NormalizedCode";
    public const string BuildingNormalizedCodeUnique = "UX_Buildings_Property_NormalizedCode";
    public const string FloorNormalizedCodeUnique = "UX_Floors_Building_NormalizedCode";
    public const string RoomNormalizedCodeUnique = "UX_Rooms_Property_NormalizedCode";
}
