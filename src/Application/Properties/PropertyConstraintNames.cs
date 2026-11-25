namespace BHMS_Backend.Application.Properties;

/// <summary>Names of the unique indexes a handler turns into a business error. The index
/// configuration and the handler share these, so a rename cannot drift apart.</summary>
public static class PropertyConstraintNames
{
    public const string PropertyNormalizedCodeUnique = "UX_Properties_NormalizedCode";
    public const string BuildingNormalizedCodeUnique = "UX_Buildings_PropertyId_NormalizedCode";
    public const string FloorNormalizedCodeUnique = "UX_Floors_BuildingId_NormalizedCode";
    public const string RoomNormalizedCodeUnique = "UX_Rooms_PropertyId_NormalizedCode";
}
