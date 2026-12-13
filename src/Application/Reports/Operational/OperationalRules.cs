namespace BHMS_Backend.Application.Reports.Operational;

internal static class OperationalRules
{
    /// <summary>How far ahead a planned end date still counts as ending soon.</summary>
    internal const int ContractEndingWindowDays = 30;

    /// <summary>The last planned end date that is ending soon; today is the first, both inclusive.</summary>
    internal static DateOnly LastEndingSoonDate(DateOnly today) =>
        today.AddDays(ContractEndingWindowDays);
}
