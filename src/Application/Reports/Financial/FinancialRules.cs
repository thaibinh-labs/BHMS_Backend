namespace BHMS_Backend.Application.Reports.Financial;

/// <summary>The edges of the overdue buckets and the size of the top list, in one place.</summary>
public static class FinancialRules
{
    public const int FirstBucketDays = 7;
    public const int SecondBucketDays = 30;
    public const int TopRooms = 5;

    /// <summary>The earliest due date still in the 1 to 7 day bucket.</summary>
    public static DateOnly OldestDueDateOfFirstBucket(DateOnly today) =>
        today.AddDays(-FirstBucketDays);

    /// <summary>The earliest due date still in the 8 to 30 day bucket.</summary>
    public static DateOnly OldestDueDateOfSecondBucket(DateOnly today) =>
        today.AddDays(-SecondBucketDays);
}
