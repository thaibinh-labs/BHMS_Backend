using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Meters;

/// <summary>Names of the unique indexes a handler turns into a business error. The index
/// configuration and the handler share these, so a rename cannot drift apart.</summary>
public static class MeterConstraintNames
{
    public const string CodeUnique = "UX_Meters_PropertyId_NormalizedCode";
    public const string ActiveSerialUnique = "UX_Meters_PropertyId_NormalizedSerial_Active";
    public const string ActiveRoomMeterUnique = "UX_MeterRooms_RoomId_Utility_Kind_Active";

    /// <summary>The duplicate error each Meter index means, for every command that writes Meters.</summary>
    internal static IReadOnlyDictionary<string, Func<ApplicationError>> Errors { get; } =
        new Dictionary<string, Func<ApplicationError>>
        {
            [CodeUnique] = MeterErrors.DuplicateCode,
            [ActiveSerialUnique] = MeterErrors.DuplicateSerial,
            [ActiveRoomMeterUnique] = MeterErrors.CoverageConflict,
        };
}
