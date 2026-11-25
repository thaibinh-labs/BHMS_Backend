namespace BHMS_Backend.Domain.Common;

/// <summary>Pure date comparisons. Callers own the current business day and the error text.</summary>
public static class DateRules
{
    /// <summary>An absent date passes; today is allowed, tomorrow is not.</summary>
    public static bool IsNotInFuture(DateOnly? date, DateOnly today) =>
        date is null || date <= today;

    /// <summary>An absent date or bound passes; the same day passes.</summary>
    public static bool IsNotBefore(DateOnly? date, DateOnly? earliest) =>
        date is null || earliest is null || date >= earliest;

    public static bool IsBetween(DateOnly date, DateOnly earliest, DateOnly latest) =>
        date >= earliest && date <= latest;
}
