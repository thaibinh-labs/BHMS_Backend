using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Services;

public static class ServiceConstraintNames
{
    public const string CodeUnique = "UX_Services_PropertyId_NormalizedCode";
    public const string UtilityUnique = "UX_Services_PropertyId_Category_Utility";
    public const string DefaultSeriesUnique = "UX_PolicySeries_ServiceId_Default";
    public const string ActiveStartUnique = "UX_PolicyVersions_SeriesId_StartMonth_Active";

    internal static IReadOnlyDictionary<string, Func<ApplicationError>> Errors { get; } =
        new Dictionary<string, Func<ApplicationError>>
        {
            [CodeUnique] = ServiceErrors.DuplicateCode,
            [UtilityUnique] = ServiceErrors.DuplicateUtility,
            [DefaultSeriesUnique] = ServiceErrors.Concurrency,
            [ActiveStartUnique] = ServiceErrors.StartTaken,
        };
}
